using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Services
{
    public static class PitStopSerialParserService
    {
        private const string Code = @"[A-Z0-9]+(?:-[A-Z0-9]+)*";
        private const string RangeSeparator = @"(?:到|至|~|—)";
        private const string PoLabel = @"(?<![A-Z0-9_])P\.?[ \t]*O\.?[ \t]*(?:NO\.?(?![A-Z_])[ \t]*[:.]?|#[:]?|号[ \t]*:?|:)";
        private const string OtherField = @"(?:MODEL[ \t]+(?:NO\.?|NUMBER)|型号|尺寸|日期|数量|[A-Z][A-Z \t]{0,30})[ \t]*:";
        private const string InlineSerialPrefix = @"(?:SERIAL(?:[ \t]+(?:NO\.?|NUMBER))?|S/N\.?|(?<![A-Z0-9_])SN\.?(?=[ \t]*:))[ \t]*:?[ \t]*";
        private const string SerialLabel =
            @"(?:(?:编辑内容|更改内容|修改内容)[ \t]*:[ \t]*)?(?:(?:流水号(?:范围|由)?|序列号(?:范围|由)?|起始码)[ \t]*:?[ \t]*(?<prefix>" + InlineSerialPrefix + @")?|(?<prefix>" + InlineSerialPrefix + @"))";
        private static readonly Regex Po = Pattern(PoLabel);
        private static readonly Regex NextField = Pattern(PoLabel + "|" + OtherField);
        // PO 值截断规则：遇到下一字段、流水号标签或常见分隔标点即止，避免吞掉同行后续说明导致漏检。
        private static readonly Regex PoValueStop = Pattern(
            PoLabel + "|" + OtherField + "|" + InlineSerialPrefix +
            @"|(?:流水号|序列号|更改内容|修改内容|编辑内容|字体|字号|一式)|[,，;；。()（）]");
        // 真实 PO 号至少包含一位数字，长度 3～25，排除 NONE / N/A / TBD 等纯英文占位词。
        private static readonly Regex PoValue = Pattern(@"^(?=.*[0-9])[A-Z0-9][A-Z0-9 /-]{1,23}[A-Z0-9]$");
        private static readonly Regex Interference = Pattern("^(?:" + PoLabel + "|" + OtherField + ")");
        private static readonly Regex Serial = Pattern("^" + SerialLabel);
        private static readonly Regex TrailingInlinePrefix = Pattern(@"(?<![A-Z0-9_/-])(" + InlineSerialPrefix + @")$");
        private static readonly Regex PrefixedRange = Pattern(
            @"(?<![A-Z0-9_/-])(?<firstPrefix>" + InlineSerialPrefix + @")?(?<first>" + Code +
            @")[ \t]*(?:" + RangeSeparator + @"|-)[ \t]*(?<lastPrefix>" + InlineSerialPrefix +
            @")(?<last>" + Code + @")(?![A-Z0-9_/-])");
        private static readonly Regex ExplicitRange = Pattern(@"(?<![A-Z0-9_/-])(" + Code + @")[ \t]*" + RangeSeparator + @"[ \t]*(" + Code + @")(?![A-Z0-9_/-])");
        private static readonly Regex DashedRange = Pattern(@"(?<![A-Z0-9_/-])" + Code + @"(?:[ \t]*-[ \t]+" + Code + @"|[ \t]+-[ \t]*" + Code + @")?(?![A-Z0-9_/-])");
        private static readonly Regex MeasurementUnitAfter = Pattern(@"^[ \t]*(?:(?:V~?|VAC|VDC|HZ|W|KW|A|MA|MM|CM|KG|G|L|ML)\b|(?:℃|°C|°F)(?![A-Z0-9]))");
        private static readonly Regex EmbeddedSerialAnchor = Pattern(@"(?<![A-Z0-9_/-])(?:流水号(?:范围|由)?|序列号(?:范围|由)?|起始码|" + InlineSerialPrefix + ")");
        private static readonly Regex SingleCode = Pattern("^" + Code + "$");
        private static readonly Regex SerialFragment = Pattern(@"\A" + Code +
            @"(?:-|[ \t]*" + RangeSeparator + @"[ \t]*(?:" + Code + @"-?)?)?\z");
        private static readonly Regex Date = Pattern(@"^[0-9]{4}-[0-9]{1,2}-[0-9]{1,2}$");
        private static readonly Regex Copies = Pattern(@"一式[ \t]*(?:两|二|2)[ \t]*份");

        internal static bool CanJoinSplitSerial(string left, string right)
        {
            // 只有标签后已经开始的号码，以及无分隔空白的编码片段，才可按字距拼接。
            left = NormalizeWidth(left).TrimStart();
            var label = Serial.Match(left);
            return label.Success && label.Length < left.Length &&
                SerialFragment.IsMatch(left.Substring(label.Length).TrimStart() + NormalizeWidth(right));
        }

        public static PitStopSerialExtractResult ParseSerial(string text, int tailWidth = 4,
            bool smartDiff = false, int? orderQuantity = null, bool singleCodeReviewed = false)
        {
            if (tailWidth < 3 || tailWidth > 6)
                throw new ArgumentOutOfRangeException(nameof(tailWidth));

            string normalized = NormalizeWidth(text ?? "");
            var ranges = new HashSet<(string First, string Last)>();
            var rangePrefixes = new Dictionary<(string First, string Last), string>();
            var singles = new HashSet<string>(StringComparer.Ordinal);
            var singlePrefixes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string input in Lines(normalized))
            {
                string originalLine = input.Trim();
                var labelMatch = Serial.Match(originalLine);
                bool labeled = labelMatch.Success;
                if (!labeled && Interference.IsMatch(originalLine))
                {
                    // 同行前半段为 PO/型号等字段，后半段带有显式流水号/S/N 标签时，只截取后半段继续解析。
                    var embedded = EmbeddedSerialAnchor.Match(originalLine);
                    if (!embedded.Success || embedded.Index == 0)
                        continue;
                    originalLine = originalLine.Substring(embedded.Index).TrimStart();
                    labelMatch = Serial.Match(originalLine);
                    labeled = labelMatch.Success;
                }

                string linePrefix = NormalizeDetectedPrefix(labelMatch.Groups["prefix"].Value);
                var remaining = new StringBuilder(originalLine);
                if (labeled)
                    MaskRange(remaining, labelMatch);

                // 保留原行的首端标签，同时支持只在尾端写 S/N 的说明。
                foreach (Match match in PrefixedRange.Matches(originalLine))
                {
                    string firstPrefix = match.Groups["firstPrefix"].Value;
                    string lastPrefix = match.Groups["lastPrefix"].Value;
                    if (!labeled && firstPrefix.Length == 0 &&
                        !lastPrefix.TrimEnd().EndsWith(":", StringComparison.Ordinal))
                        continue;

                    string first = match.Groups["first"].Value;
                    string last = match.Groups["last"].Value;
                    if (SameShape(first, last))
                    {
                        string detected = NormalizeDetectedPrefix(firstPrefix.Length == 0 ? lastPrefix : firstPrefix);
                        AddRange(first, last, ranges, rangePrefixes, detected);
                        MaskRange(remaining, match);
                    }
                }

                // 只屏蔽已经处理的范围，继续核对同一行里的其他范围。
                string line = remaining.ToString();
                foreach (Match match in ExplicitRange.Matches(line))
                {
                    string detected = linePrefix ?? ExtractPrefixBefore(line, match.Index);
                    AddRange(match.Groups[1].Value, match.Groups[2].Value, ranges, rangePrefixes, detected);
                    MaskRange(remaining, match);
                }

                line = remaining.ToString();
                foreach (Match match in DashedRange.Matches(line))
                {
                    string value = match.Value;
                    if (value.Length > 257 || Date.IsMatch(value))
                        continue;
                    // 排除铭牌中的电气/物理参数范围（如 "220-240 V~"、"50-60 Hz"）。
                    string trailing = line.Substring(match.Index + match.Length);
                    if (MeasurementUnitAfter.IsMatch(trailing))
                        continue;
                    string detected = linePrefix ?? ExtractPrefixBefore(line, match.Index);
                    for (int index = value.IndexOf('-'); index >= 0; index = value.IndexOf('-', index + 1))
                    {
                        string first = value.Substring(0, index).TrimEnd();
                        string last = value.Substring(index + 1).TrimStart();
                        if (SameShape(first, last))
                            AddRange(first, last, ranges, rangePrefixes, detected);
                    }
                }

                string single = originalLine.Substring(labelMatch.Length).Trim();
                if (labeled && IsCode(single))
                {
                    singles.Add(single);
                    if (!string.IsNullOrEmpty(linePrefix) && !singlePrefixes.ContainsKey(single))
                        singlePrefixes[single] = linePrefix;
                }
            }

            var result = new PitStopSerialExtractResult
            {
                CopiesPerNumber = Copies.IsMatch(normalized) ? 2 : 1,
                Candidates = Array.Empty<PitStopSerialCounter>(),
                Suggestions = Array.Empty<PitStopSerialCounter>()
            };
            bool MatchesQuantity(long count) => !orderQuantity.HasValue ||
                count == orderQuantity.Value || count * result.CopiesPerNumber == orderQuantity.Value;

            if (ranges.Count != 1)
            {
                if (ranges.Count == 0 && singles.Count == 1 && MatchesQuantity(1))
                {
                    result.FirstCode = singles.Single();
                    if (singlePrefixes.TryGetValue(result.FirstCode, out string singlePrefix))
                        result.DetectedPrefix = singlePrefix;
                    // 数量无法证明孤立码的字符完整。只有操作员核对过裁片才能复制孤立码。
                    if (singleCodeReviewed)
                        result.CopyableFirstCode = result.FirstCode;
                }
                result.Warning = ranges.Count > 1 ? "找到多个流水号范围，请确认原稿。" : "未确认完整流水号范围。";
                return result;
            }

            (string firstCode, string lastCode) = ranges.Single();
            result.FirstCode = firstCode;
            result.LastCode = lastCode;
            if (rangePrefixes.TryGetValue((firstCode, lastCode), out string rangePrefix))
                result.DetectedPrefix = rangePrefix;
            var candidates = FindCounters(firstCode, lastCode);
            result.Candidates = candidates;
            result.Suggestions = orderQuantity.HasValue ? candidates.Where(item => MatchesQuantity(item.Count)).ToArray() : candidates;
            // 已验证的范围首码可单独复制。形状不符的范围仍显示端点以帮助人工复核。
            if (candidates.Count > 0 || firstCode == lastCode)
                result.CopyableFirstCode = firstCode;

            if (smartDiff && candidates.Count > 0)
            {
                bool sameSequence = candidates.All(item =>
                    string.Equals(item.Suffix, candidates[0].Suffix, StringComparison.Ordinal) &&
                    item.Count == candidates[0].Count);
                if (sameSequence && MatchesQuantity(candidates[0].Count))
                {
                    result.Selected = candidates.FirstOrDefault(item => item.Width == tailWidth)
                        ?? candidates[candidates.Count - 1];
                }
            }
            if (!smartDiff)
            {
                // 允许固定非数字结尾后缀（如 "...3243V1" 里的 "V1"），后缀不以数字开头时右边界唯一无歧义。
                result.Selected = result.Suggestions.SingleOrDefault(item =>
                    item.Width == tailWidth && IsFixedNonDigitSuffix(item.Suffix));
                if (firstCode == lastCode && firstCode.Length >= tailWidth &&
                    MatchesQuantity(1))
                {
                    string tail = firstCode.Substring(firstCode.Length - tailWidth);
                    if (tail.All(IsDigit))
                    {
                        long value = long.Parse(tail, CultureInfo.InvariantCulture);
                        result.Selected = new PitStopSerialCounter(
                            firstCode.Substring(0, firstCode.Length - tailWidth), "", tailWidth, value, value);
                    }
                }
            }

            // 中间变动位后紧跟纯数字（如 "122S0011226→122S1001226"）时，若文件名张数在所有候选中
            // 唯一命中同一右边界序列（计入一式两份），则安全自动选中，避免误吞前缀非零数字。
            if (result.Selected == null && orderQuantity.HasValue)
            {
                var qtyMatches = result.Suggestions;
                if (qtyMatches.Count > 0 &&
                    qtyMatches.All(item =>
                        string.Equals(item.Suffix, qtyMatches[0].Suffix, StringComparison.Ordinal) &&
                        item.Count == qtyMatches[0].Count))
                {
                    long minStart = qtyMatches.Min(item => item.Start);
                    var preferred = qtyMatches.Where(item => item.Start == minStart).ToList();
                    result.Selected = preferred.FirstOrDefault(item => item.Width == tailWidth)
                        ?? preferred[preferred.Count - 1];
                }
            }

            if (result.Selected == null)
            {
                result.Warning = candidates.Count == 0
                    ? "首尾码不构成固定宽度的递增号段，请核对进位、顺序或固定字符。"
                    : orderQuantity.HasValue && result.Suggestions.Count == 0
                        ? "号段计算结果与订单数量不一致，请复核。"
                        : "请确认实际变化位后复制。";
            }
            return result;
        }

        /// <summary>
        /// 为「按首码确认放行」提取可用的首码计数基线（推荐项排在首位）。
        /// 支持：数量不符、变化位歧义、倒序尾码、同首尾码或孤立首码。
        /// </summary>
        public static IReadOnlyList<PitStopSerialCounter> BuildReleaseBases(PitStopSerialExtractResult serial, int tailWidth = 4)
        {
            if (serial == null)
                return Array.Empty<PitStopSerialCounter>();

            int safeWidth = tailWidth >= 3 && tailWidth <= 6 ? tailWidth : 4;
            var ordered = new List<PitStopSerialCounter>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            void AddUnique(PitStopSerialCounter item)
            {
                if (item == null)
                    return;
                string key = $"{item.Prefix}\u0001{item.Suffix}\u0001{item.Width}\u0001{item.Start}";
                if (seen.Add(key))
                    ordered.Add(item);
            }

            if (serial.Candidates != null && serial.Candidates.Count > 0)
            {
                var candidates = serial.Candidates;
                PitStopSerialCounter preferred =
                    serial.Selected
                    ?? candidates.FirstOrDefault(c => c.Width == safeWidth && IsFixedNonDigitSuffix(c.Suffix))
                    ?? candidates.FirstOrDefault(c => c.Width == safeWidth)
                    ?? candidates.LastOrDefault(c => IsFixedNonDigitSuffix(c.Suffix))
                    ?? candidates[candidates.Count - 1];
                AddUnique(preferred);
                foreach (var item in candidates.OrderByDescending(c => IsFixedNonDigitSuffix(c.Suffix))
                    .ThenBy(c => Math.Abs(c.Width - safeWidth))
                    .ThenByDescending(c => c.Width))
                {
                    AddUnique(item);
                }
                return ordered;
            }

            string first = serial.FirstCode;
            if (string.IsNullOrWhiteSpace(first))
                return Array.Empty<PitStopSerialCounter>();

            // 若存在同长度但倒序/超限的起止码，仍可按差异数字段定位首码变化位（保留 V1 等固定后缀）。
            string last = serial.LastCode;
            if (!string.IsNullOrWhiteSpace(last) && first.Length == last.Length &&
                !string.Equals(first, last, StringComparison.Ordinal))
            {
                var diffBases = FindDiffBasesFromFirst(first, last);
                if (diffBases.Count > 0)
                {
                    var preferred = diffBases.FirstOrDefault(c => c.Width == safeWidth && IsFixedNonDigitSuffix(c.Suffix))
                        ?? diffBases.FirstOrDefault(c => c.Width == safeWidth)
                        ?? diffBases[diffBases.Count - 1];
                    AddUnique(preferred);
                    foreach (var item in diffBases.OrderByDescending(c => IsFixedNonDigitSuffix(c.Suffix))
                        .ThenBy(c => Math.Abs(c.Width - safeWidth))
                        .ThenByDescending(c => c.Width))
                    {
                        AddUnique(item);
                    }
                    return ordered;
                }
            }

            // 单码或首尾相同：优先取最靠右且长度 >= safeWidth 的数字段，避免误把 V1 中的 1 当作流水号。
            var runs = new List<(int Start, int Length)>();
            for (int i = 0; i < first.Length; )
            {
                if (!IsDigit(first[i]))
                {
                    i++;
                    continue;
                }
                int runStart = i;
                while (i < first.Length && IsDigit(first[i]))
                    i++;
                runs.Add((runStart, i - runStart));
            }
            if (runs.Count == 0)
                return Array.Empty<PitStopSerialCounter>();

            var targetRun = runs.LastOrDefault(r => r.Length >= safeWidth);
            if (targetRun.Length == 0)
                targetRun = runs[runs.Count - 1];

            int runEnd = targetRun.Start + targetRun.Length;
            int primaryWidth = Math.Min(targetRun.Length, safeWidth);
            int primaryStart = runEnd - primaryWidth;
            if (primaryWidth <= 18 && long.TryParse(first.Substring(primaryStart, primaryWidth), NumberStyles.None,
                CultureInfo.InvariantCulture, out long primaryVal))
            {
                AddUnique(new PitStopSerialCounter(
                    first.Substring(0, primaryStart), first.Substring(runEnd), primaryWidth, primaryVal, primaryVal));
            }
            if (targetRun.Length > primaryWidth && targetRun.Length <= 18 &&
                long.TryParse(first.Substring(targetRun.Start, targetRun.Length), NumberStyles.None,
                    CultureInfo.InvariantCulture, out long fullVal))
            {
                AddUnique(new PitStopSerialCounter(
                    first.Substring(0, targetRun.Start), first.Substring(runEnd), targetRun.Length, fullVal, fullVal));
            }
            return ordered;
        }

        private static List<PitStopSerialCounter> FindDiffBasesFromFirst(string first, string last)
        {
            var results = new List<PitStopSerialCounter>();
            int left = 0;
            while (left < first.Length && first[left] == last[left])
                left++;
            int right = first.Length - 1;
            while (right > left && first[right] == last[right])
                right--;
            for (int i = left; i <= right; i++)
            {
                if (!IsDigit(first[i]) || !IsDigit(last[i]))
                    return results;
            }
            for (int start = left; start >= 0 && IsDigit(first[start]); start--)
            {
                for (int end = right; end < first.Length && IsDigit(first[end]); end++)
                {
                    int width = end - start + 1;
                    if (width > 18)
                        break;
                    if (long.TryParse(first.Substring(start, width), NumberStyles.None,
                        CultureInfo.InvariantCulture, out long from))
                    {
                        results.Add(new PitStopSerialCounter(
                            first.Substring(0, start), first.Substring(end + 1), width, from, from));
                    }
                }
            }
            return results;
        }

        public static PitStopPoResult ComparePo(string body, string instructions, bool regionsVerified)
        {
            var left = ReadPo(body);
            var right = ReadPo(instructions);
            var result = new PitStopPoResult
            {
                BodyValues = left.Values,
                InstructionValues = right.Values,
                HasDetectedPo = left.HasLabel || right.HasLabel
            };

            if (!regionsVerified || left.Ambiguous || right.Ambiguous)
                return result;
            if (left.Values.Count == 1 && right.Values.Count == 1)
            {
                result.Status = NormalizeWidth(left.Values[0]).ToUpperInvariant() ==
                    NormalizeWidth(right.Values[0]).ToUpperInvariant()
                    ? PitStopPoStatus.Consistent : PitStopPoStatus.Mismatch;
            }
            else if (left.Values.Count == 1 || right.Values.Count == 1)
                result.Status = PitStopPoStatus.SingleSideOnly;
            else
                result.Status = PitStopPoStatus.NotDetected;

            return result;
        }

        /// <summary>
        /// 综合分析页面 PO：
        /// 1. 已手动框选或有人工 OCR 时按双区严格比对；
        /// 2. 未手动框选时先全页扫描是否存在 PO 标签：全页无 PO 则返回 HasDetectedPo=false 供界面隐藏；
        /// 3. 全页存在 PO 时，若存在明确的正文/说明分界锚点则自动双区比对，否则保留 HasDetectedPo=true 提醒人工框选。
        /// </summary>
        public static PitStopPoResult AnalyzePo(
            IReadOnlyList<PitStopPdfTextLine> lines,
            RectangleF bodyRegion,
            RectangleF instructionRegion,
            IEnumerable<string> instructionAnchors,
            string ocrBody = null,
            string ocrInstructions = null)
        {
            lines ??= Array.Empty<PitStopPdfTextLine>();
            bool hasManualSelection = (!bodyRegion.IsEmpty && !instructionRegion.IsEmpty) ||
                ocrBody != null || ocrInstructions != null;

            if (hasManualSelection)
            {
                bool regionsValid = !bodyRegion.IsEmpty && !instructionRegion.IsEmpty &&
                    !bodyRegion.IntersectsWith(instructionRegion) &&
                    lines.All(line => (!bodyRegion.IntersectsWith(line.Bounds) || bodyRegion.Contains(line.Bounds)) &&
                                      (!instructionRegion.IntersectsWith(line.Bounds) || instructionRegion.Contains(line.Bounds)));
                string bodyText = ocrBody ?? string.Join("\n", lines.Where(line => bodyRegion.Contains(line.Bounds)).Select(line => line.Text));
                string instText = ocrInstructions ?? string.Join("\n", lines.Where(line => instructionRegion.Contains(line.Bounds)).Select(line => line.Text));
                return ComparePo(bodyText, instText, regionsValid);
            }

            // 未手动框选：先检查整页是否确实出现任何 PO 标签，避免对无 PO 稿件产生干扰。
            string fullText = string.Join("\n", lines.Select(line => line.Text));
            var fullScan = ReadPo(fullText);
            if (!fullScan.HasLabel)
            {
                return new PitStopPoResult
                {
                    Status = PitStopPoStatus.NotDetected,
                    BodyValues = Array.Empty<string>(),
                    InstructionValues = Array.Empty<string>(),
                    HasDetectedPo = false
                };
            }

            // 全页检出了 PO：若存在明确的更改说明分界线，自动按上下双区比对。
            float anchorTop = 0f;
            if (instructionAnchors != null)
            {
                string[] anchors = instructionAnchors.Where(a => !string.IsNullOrWhiteSpace(a)).ToArray();
                if (anchors.Length > 0)
                {
                    anchorTop = lines
                        .Where(line => anchors.Any(keyword => line.Text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0))
                        .Select(line => line.Bounds.Top)
                        .DefaultIfEmpty(0f)
                        .Min();
                }
            }

            if (anchorTop > 0.15f)
            {
                const float tolerance = 0.01f;
                var bodyLines = lines.Where(line => line.Bounds.Bottom <= anchorTop + tolerance).Select(line => line.Text);
                var instLines = lines.Where(line => line.Bounds.Bottom > anchorTop + tolerance).Select(line => line.Text);
                var compared = ComparePo(string.Join("\n", bodyLines), string.Join("\n", instLines), regionsVerified: true);
                compared.HasDetectedPo = true;
                compared.IsAutoSplit = true;
                return compared;
            }

            // 页面有 PO 但无明确上下分界线：宁可提醒不漏检，要求人工框选核对。
            return new PitStopPoResult
            {
                Status = PitStopPoStatus.NeedsReview,
                BodyValues = Array.Empty<string>(),
                InstructionValues = fullScan.Values,
                HasDetectedPo = true,
                IsAutoSplit = false
            };
        }

        public static bool CanAutoCopy(bool enabled, bool sourceVerified, bool pageMappingConfirmed,
            bool actionVerified, bool serialConfirmed) =>
            enabled && sourceVerified && pageMappingConfirmed && actionVerified && serialConfirmed;

        private static readonly Regex CodeToken = Pattern(@"(?<![A-Z0-9_/-])(" + Code + @")(?![A-Z0-9_/-])");
        private static readonly Regex LabeledProductCode = Pattern(
            @"(?<![A-Z0-9_/-])(?<prefix>" + InlineSerialPrefix + @")(?<code>" + Code + @")(?![A-Z0-9_/-])");

        internal static string FindProductSerialPrefix(IReadOnlyList<PitStopPdfTextLine> lines, string firstCode,
            RectangleF bodyRegion, RectangleF instructionRegion, IEnumerable<string> instructionAnchors)
        {
            if (lines.Count == 0 || string.IsNullOrWhiteSpace(firstCode))
                return null;

            var productLines = GetProductLines(lines, bodyRegion, instructionRegion, instructionAnchors,
                out bool hasSplit, anchorTolerance: 0f);
            if (!hasSplit)
                return null;

            string normalizedCode = NormalizeWidth(firstCode);
            string detected = null;
            foreach (var line in productLines)
            {
                if (!instructionRegion.IsEmpty && instructionRegion.IntersectsWith(line.Bounds))
                    continue;

                string text = NormalizeWidth(line.Text).TrimStart();
                if (!Serial.IsMatch(text) && Interference.IsMatch(text))
                    continue;

                foreach (Match match in LabeledProductCode.Matches(text))
                {
                    if (!string.Equals(match.Groups["code"].Value, normalizedCode, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string label = match.Groups["prefix"].Value;
                    if (label.All(char.IsLetter))
                        continue;

                    string prefix = NormalizeDetectedPrefix(label);
                    if (detected != null && !string.Equals(detected, prefix, StringComparison.Ordinal))
                        return null;
                    detected = prefix;
                }
            }
            return detected;
        }

        /// <summary>
        /// 识别成品正文区中流水号位置的字体名称与实际渲染字号（pt）。
        /// 仅匹配成品区明文，若页面存在更改说明区且成品区无明文流水号，则返回已转曲/未检出标记，不误用说明区字样。
        /// </summary>
        public static PitStopSerialStyleInfo FindProductSerialStyle(
            IReadOnlyList<PitStopPdfTextLine> lines,
            PitStopSerialExtractResult serial,
            RectangleF bodyRegion,
            RectangleF instructionRegion,
            IEnumerable<string> instructionAnchors = null)
        {
            if (lines == null || lines.Count == 0 || serial == null)
                return null;

            var productLines = GetProductLines(lines, bodyRegion, instructionRegion, instructionAnchors,
                out bool hasSplit);
            var match = MatchBestSerialStyle(productLines, serial, isFromProductArea: hasSplit);
            if (match != null)
                return match;

            // 成品区若因字距较大将同一流水号拆成同高度相邻片段（如 "JN091UK01" + "100127000001"），按行带合并后再匹配。
            var stitchedLines = StitchSameRowLines(productLines);
            if (stitchedLines.Count > 0)
            {
                match = MatchBestSerialStyle(stitchedLines, serial, isFromProductArea: hasSplit);
                if (match != null)
                    return match;
            }

            // 若成品区尚未填入占位数字、但保留了明确的流水号标签（如 "Serial No.:" / "S/N:"），取该标签样式供参考。
            match = MatchProductSerialLabelStyle(productLines, isFromProductArea: hasSplit);
            if (match != null)
                return match;

            // 已明确区分成品区与说明区，但成品区没有可识别的明文流水号（常见于成品转曲或纯空白占位）
            if (hasSplit && (!string.IsNullOrWhiteSpace(serial.FirstCode) || serial.Selected != null))
            {
                return new PitStopSerialStyleInfo
                {
                    IsFromProductArea = true,
                    IsOutlinedOrMissing = true
                };
            }

            return null;
        }

        private static List<PitStopPdfTextLine> GetProductLines(IReadOnlyList<PitStopPdfTextLine> lines,
            RectangleF bodyRegion, RectangleF instructionRegion, IEnumerable<string> instructionAnchors,
            out bool hasSplit, float anchorTolerance = 0.01f)
        {
            bool hasExplicitBody = !bodyRegion.IsEmpty;
            float anchorTop = 0f;
            if (!hasExplicitBody && instructionAnchors != null)
            {
                string[] anchors = instructionAnchors.Where(a => !string.IsNullOrWhiteSpace(a)).ToArray();
                if (anchors.Length > 0)
                {
                    anchorTop = lines
                        .Where(line => anchors.Any(keyword => line.Text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0))
                        .Select(line => line.Bounds.Top)
                        .DefaultIfEmpty(0f)
                        .Min();
                }
            }

            hasSplit = hasExplicitBody || anchorTop > 0.15f;
            if (hasExplicitBody)
            {
                return lines.Where(line =>
                    bodyRegion.Contains(line.Bounds) &&
                    (instructionRegion.IsEmpty || !instructionRegion.Contains(line.Bounds))).ToList();
            }
            return hasSplit
                ? lines.Where(line => line.Bounds.Bottom <= anchorTop + anchorTolerance).ToList()
                : lines.ToList();
        }

        private static List<PitStopPdfTextLine> StitchSameRowLines(IReadOnlyList<PitStopPdfTextLine> sourceLines)
        {
            var stitched = new List<PitStopPdfTextLine>();
            if (sourceLines == null || sourceLines.Count < 2)
                return stitched;

            var ordered = sourceLines
                .Where(line => line.Spans != null && line.Spans.Count > 0 && !string.IsNullOrWhiteSpace(line.Text))
                .OrderBy(line => line.Bounds.Top)
                .ThenBy(line => line.Bounds.Left)
                .ToList();

            var used = new bool[ordered.Count];
            for (int i = 0; i < ordered.Count; i++)
            {
                if (used[i])
                    continue;

                var group = new List<PitStopPdfTextLine> { ordered[i] };
                used[i] = true;
                float refTop = ordered[i].Bounds.Top;
                float refHeight = Math.Max(0.004f, ordered[i].Bounds.Height);

                for (int j = i + 1; j < ordered.Count; j++)
                {
                    if (used[j])
                        continue;
                    float candHeight = Math.Max(0.004f, ordered[j].Bounds.Height);
                    float yTolerance = Math.Max(0.002f, Math.Min(refHeight, candHeight) * 0.45f);
                    if (Math.Abs(ordered[j].Bounds.Top - refTop) <= yTolerance)
                    {
                        group.Add(ordered[j]);
                        used[j] = true;
                    }
                }

                if (group.Count < 2)
                    continue;

                group.Sort((a, b) => a.Bounds.Left.CompareTo(b.Bounds.Left));
                // 仅对紧邻片段做无空格拼接（间隔不超过 0.08 归一化页宽），避免误把远距离两列拼在一起。
                var run = new List<PitStopPdfTextLine> { group[0] };
                for (int k = 1; k < group.Count; k++)
                {
                    float gap = group[k].Bounds.Left - run[run.Count - 1].Bounds.Right;
                    if (gap >= -0.01f && gap <= 0.08f)
                    {
                        run.Add(group[k]);
                    }
                    else
                    {
                        if (run.Count >= 2)
                            stitched.Add(CombineRun(run));
                        run = new List<PitStopPdfTextLine> { group[k] };
                    }
                }
                if (run.Count >= 2)
                    stitched.Add(CombineRun(run));
            }
            return stitched;
        }

        private static PitStopPdfTextLine CombineRun(List<PitStopPdfTextLine> run)
        {
            string text = string.Concat(run.Select(item => item.Text.Trim()));
            var bounds = run[0].Bounds;
            var spans = new List<PitStopPdfTextSpan>();
            foreach (var item in run)
            {
                bounds = RectangleF.Union(bounds, item.Bounds);
                spans.AddRange(item.Spans);
            }
            return new PitStopPdfTextLine(text, bounds, spans);
        }

        private static readonly Regex StandaloneSerialLabel = Pattern(@"^(?:SERIAL(?:[ \t]+(?:NO\.?|NUMBER))?|S/N\.?)[ \t]*:?$");

        private static PitStopSerialStyleInfo MatchProductSerialLabelStyle(
            IReadOnlyList<PitStopPdfTextLine> candidateLines,
            bool isFromProductArea)
        {
            foreach (var line in candidateLines)
            {
                if (line.Spans == null || line.Spans.Count == 0)
                    continue;
                string normalized = NormalizeWidth(line.Text ?? "").Trim();
                if (!StandaloneSerialLabel.IsMatch(normalized))
                    continue;

                var span = line.Spans.LastOrDefault(s => !string.IsNullOrWhiteSpace(s.FontName) || s.FontSizePt.HasValue);
                if (span != null)
                {
                    return new PitStopSerialStyleInfo
                    {
                        FontName = span.FontName,
                        FontSizePt = span.FontSizePt,
                        MatchedText = line.Text.Trim(),
                        IsFromProductArea = isFromProductArea,
                        IsOutlinedOrMissing = false
                    };
                }
            }
            return null;
        }

        private static PitStopSerialStyleInfo MatchBestSerialStyle(
            IReadOnlyList<PitStopPdfTextLine> candidateLines,
            PitStopSerialExtractResult serial,
            bool isFromProductArea)
        {
            string first = string.IsNullOrWhiteSpace(serial.FirstCode) ? null : NormalizeWidth(serial.FirstCode).ToUpperInvariant();
            string last = string.IsNullOrWhiteSpace(serial.LastCode) ? null : NormalizeWidth(serial.LastCode).ToUpperInvariant();
            string prefix = serial.Selected != null && !string.IsNullOrWhiteSpace(serial.Selected.Prefix)
                ? NormalizeWidth(serial.Selected.Prefix).ToUpperInvariant()
                : null;

            PitStopSerialStyleInfo best = null;
            int bestScore = 0;

            foreach (var line in candidateLines)
            {
                if (line.Spans == null || line.Spans.Count == 0)
                    continue;

                string normalizedLine = NormalizeWidth(line.Text ?? "").Trim();
                if (string.IsNullOrEmpty(normalizedLine))
                    continue;

                bool isSerialLabeled = Serial.IsMatch(normalizedLine);
                if (!isSerialLabeled && Interference.IsMatch(normalizedLine))
                    continue;

                string searchLine = isSerialLabeled ? Serial.Replace(normalizedLine, "", 1).Trim() : normalizedLine;
                bool isRangeStatement = ExplicitRange.IsMatch(searchLine);

                foreach (Match tokenMatch in CodeToken.Matches(searchLine))
                {
                    string token = tokenMatch.Groups[1].Value.ToUpperInvariant();
                    if (Date.IsMatch(token) || !token.Any(IsDigit))
                        continue;

                    int score = ScoreSerialCandidate(token, first, last, prefix, isSerialLabeled, isRangeStatement);
                    if (score <= 0)
                        continue;

                    var span = FindBestSpanForToken(line.Spans, token);
                    if (span == null || (string.IsNullOrWhiteSpace(span.FontName) && !span.FontSizePt.HasValue))
                        continue;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = new PitStopSerialStyleInfo
                        {
                            FontName = span.FontName,
                            FontSizePt = span.FontSizePt,
                            MatchedText = tokenMatch.Groups[1].Value,
                            IsFromProductArea = isFromProductArea,
                            IsOutlinedOrMissing = false
                        };
                    }
                }
            }

            return best;
        }

        private static int ScoreSerialCandidate(string token, string first, string last, string prefix,
            bool isSerialLabeled, bool isRangeStatement)
        {
            int score = 0;
            if (first != null && string.Equals(token, first, StringComparison.Ordinal))
                score = 100;
            else if (last != null && string.Equals(token, last, StringComparison.Ordinal))
                score = 98;
            else if (first != null && SameShape(token, first))
                score = 85;
            else if (prefix != null && prefix.Length >= 3 && token.StartsWith(prefix, StringComparison.Ordinal) &&
                token.Length >= prefix.Length + 2)
                score = 72;
            else if (isSerialLabeled && token.Length >= 4)
                score = 55;

            if (score > 0 && isRangeStatement)
                score -= 10;

            return score;
        }

        private static PitStopPdfTextSpan FindBestSpanForToken(IReadOnlyList<PitStopPdfTextSpan> spans, string tokenUpper)
        {
            // 提取流水号中最后一段连续数字（兼容带非数字后缀如 3683V1，避免倒取只得到 "1"）。
            string lastDigitRun = ExtractLastMultiDigitRun(tokenUpper);
            PitStopPdfTextSpan bestDigitMatch = null;
            PitStopPdfTextSpan bestOverlap = null;
            int bestOverlapLength = 0;

            foreach (var span in spans)
            {
                if (string.IsNullOrWhiteSpace(span.Text))
                    continue;
                string spanNorm = NormalizeWidth(span.Text).ToUpperInvariant();
                if (spanNorm.Contains(tokenUpper))
                    return span;

                if (lastDigitRun.Length >= 2 && spanNorm.Contains(lastDigitRun))
                {
                    bestDigitMatch = span;
                }
                else if (bestDigitMatch == null)
                {
                    int overlap = LongestTokenOverlap(spanNorm, tokenUpper);
                    if (overlap > bestOverlapLength)
                    {
                        bestOverlapLength = overlap;
                        bestOverlap = span;
                    }
                }
            }

            return bestDigitMatch ?? bestOverlap ?? spans.LastOrDefault(s => !string.IsNullOrWhiteSpace(s.FontName) || s.FontSizePt.HasValue);
        }

        private static string ExtractLastMultiDigitRun(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            int end = text.Length - 1;
            while (end >= 0)
            {
                while (end >= 0 && !IsDigit(text[end]))
                    end--;
                if (end < 0)
                    return "";
                int start = end;
                while (start > 0 && IsDigit(text[start - 1]))
                    start--;
                int length = end - start + 1;
                if (length >= 2)
                    return text.Substring(start, length);
                end = start - 1;
            }
            return "";
        }

        private static int LongestTokenOverlap(string spanNorm, string tokenUpper)
        {
            int best = 0;
            for (int i = 0; i < spanNorm.Length; i++)
            {
                for (int j = 0; j < tokenUpper.Length; j++)
                {
                    int len = 0;
                    while (i + len < spanNorm.Length && j + len < tokenUpper.Length &&
                           spanNorm[i + len] == tokenUpper[j + len])
                        len++;
                    if (len > best)
                        best = len;
                }
            }
            return best >= 2 ? best : 0;
        }

        private static (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) ReadPo(string text)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool malformed = false;
            bool hasLabel = false;
            string[] lines = Lines(text ?? "");
            for (int index = 0; index < lines.Length; index++)
            {
                string line = NormalizeWidth(lines[index]);
                foreach (Match label in Po.Matches(line))
                {
                    hasLabel = true;
                    int start = label.Index + label.Length;
                    var field = PoValueStop.Match(line, start);
                    int end = field.Success ? field.Index : line.Length;
                    string actual = lines[index].Substring(start, end - start).Trim();
                    if (!field.Success && actual.Length == 0 && index + 1 < lines.Length &&
                        !PoValueStop.IsMatch(NormalizeWidth(lines[index + 1])))
                        actual = lines[index + 1].Trim();

                    string canonical = NormalizeWidth(actual);
                    if (!PoValue.IsMatch(canonical))
                        malformed = true;
                    if (actual.Length > 0 && !values.ContainsKey(canonical.ToUpperInvariant()))
                        values.Add(canonical.ToUpperInvariant(), actual);
                }
            }
            return (values.Values.ToArray(), malformed || values.Count > 1, hasLabel);
        }

        private static void AddRange(string first, string last, HashSet<(string First, string Last)> ranges,
            Dictionary<(string First, string Last), string> rangePrefixes, string detectedPrefix)
        {
            if (IsCode(first) && IsCode(last) && !Date.IsMatch(first) && !Date.IsMatch(last))
            {
                var key = (first, last);
                ranges.Add(key);
                if (!string.IsNullOrEmpty(detectedPrefix) && !rangePrefixes.ContainsKey(key))
                    rangePrefixes[key] = detectedPrefix;
            }
        }

        private static void MaskRange(StringBuilder line, Match match)
        {
            for (int offset = match.Index; offset < match.Index + match.Length; offset++)
                line[offset] = ' ';
        }

        private static string ExtractPrefixBefore(string line, int matchIndex)
        {
            if (matchIndex <= 0)
                return null;
            var match = TrailingInlinePrefix.Match(line.Substring(0, matchIndex));
            return match.Success ? NormalizeDetectedPrefix(match.Groups[1].Value) : null;
        }

        private static string NormalizeDetectedPrefix(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            string trimmedStart = raw.TrimStart();
            if (trimmedStart.Length == 0)
                return null;
            bool hadTrailingSpace = char.IsWhiteSpace(trimmedStart[trimmedStart.Length - 1]);
            string core = trimmedStart.TrimEnd();
            return hadTrailingSpace ? core + " " : core;
        }

        private static bool SameShape(string first, string last)
        {
            if (first.Length != last.Length || !IsCode(first) || !IsCode(last))
                return false;
            int identical = 0;
            for (int index = 0; index < first.Length; index++)
            {
                if (first[index] == last[index])
                    identical++;
                else if (!IsDigit(first[index]) || !IsDigit(last[index]))
                    return false;
            }

            // 避免把普通订单号或尺寸里的单个连字符当作范围分隔符。
            return identical >= 2;
        }

        private static bool IsCode(string value) =>
            value.Length <= 128 && SingleCode.IsMatch(value) && value.Any(IsDigit);

        private static List<PitStopSerialCounter> FindCounters(string first, string last)
        {
            var candidates = new List<PitStopSerialCounter>();
            if (first.Length != last.Length)
                return candidates;

            int left = 0;
            while (left < first.Length && first[left] == last[left])
                left++;
            if (left == first.Length)
                return candidates;

            int right = first.Length - 1;
            while (right > left && first[right] == last[right])
                right--;

            for (int index = left; index <= right; index++)
            {
                if (!IsDigit(first[index]) || !IsDigit(last[index]))
                    return candidates;
            }

            // 枚举覆盖全部差异的数字字段，同时保留固定的前缀和后缀。
            for (int start = left; start >= 0 && IsDigit(first[start]); start--)
            {
                for (int end = right; end < first.Length && IsDigit(first[end]); end++)
                {
                    int width = end - start + 1;
                    if (width > 18)
                        break;
                    long from = long.Parse(first.Substring(start, width), CultureInfo.InvariantCulture);
                    long to = long.Parse(last.Substring(start, width), CultureInfo.InvariantCulture);
                    if (to >= from && to - from < 100000)
                        candidates.Add(new PitStopSerialCounter(first.Substring(0, start),
                            first.Substring(end + 1), width, from, to));
                }
            }
            return candidates;
        }

        private static bool IsDigit(char value) => value >= '0' && value <= '9';

        private static bool IsFixedNonDigitSuffix(string suffix) =>
            string.IsNullOrEmpty(suffix) || !IsDigit(suffix[0]);

        private static string[] Lines(string text) =>
            text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        private static Regex Pattern(string pattern) =>
            new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

        private static string NormalizeWidth(string text)
        {
            return new string(text.Select(value =>
                value >= '！' && value <= '～' ? (char)(value - 0xFEE0) : value == '　' ? ' ' : value).ToArray());
        }
    }
}
