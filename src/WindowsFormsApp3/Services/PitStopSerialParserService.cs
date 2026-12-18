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
        private const string Code = @"[A-Z0-9]+(?:[-/][A-Z0-9]+)*";
        private const string RangeSeparator = @"(?:到|至|~|—)";
        private const string PoLabel =
            @"(?<![A-Z0-9_])(?:P\.?[ \t]*O\.?[ \t]*(?:NO\.?(?![A-Z_])[ \t]*[:.]?|#[:]?|号[ \t]*:?|:)|CUST(?:OMER)?\.?[ \t]+ORDER[ \t]*(?:NO\.?(?![A-Z_])[ \t]*[:.]?|#[:]?|:)|客户订单号[ \t]*:?)";
        private const string ProdDateLabel =
            @"(?<![A-Z0-9_])(?:PROD(?:UCTION)?\.?[ \t]+DATE|MFG\.?[ \t]+DATE|MANUFACTUR(?:E|ING)[ \t]+DATE|生产日期|制造日期)(?:[ \t]*:|(?![A-Z0-9_]))[ \t]*";
        private const string LotLabel =
            @"(?<![A-Z0-9_])(?:LOT[ \t]*(?:NO\.?(?![A-Z_])[ \t]*[:.]?|#[:]?|:)|BATCH[ \t]*(?:NO\.?(?![A-Z_])[ \t]*[:.]?|#[:]?|:)|(?:生产)?批号[ \t]*:?)";
        private const string KnownTableHeaderStop =
            @"(?<![A-Z0-9_])(?:P\.?[ \t]*O\.?[ \t]*(?:NO\.?|#|号)?|CUST(?:OMER)?\.?[ \t]+ORDER[ \t]*(?:NO\.?|#)?|客户订单号|PROD(?:UCTION)?\.?[ \t]+DATE|MFG\.?[ \t]+DATE|生产日期|制造日期|BEST[ \t]+BEFORE(?:[ \t]+DATE)?|LOT[ \t]*(?:NO\.?|#)?|BATCH[ \t]*(?:NO\.?|#)?|(?:生产)?批号)(?![A-Z0-9_])";
        private const string OtherField = @"(?:MODEL[ \t]+(?:NO\.?|NUMBER)|型号|尺寸|日期|数量|[A-Z][A-Z \t\.]{0,30})[ \t]*:";
        private const string InlineSerialPrefix = @"(?:SERIAL(?:[ \t]+(?:NO\.?|NUMBER))?|(?<!\.)S[/.]N\.?|(?<![A-Z0-9_])SN\.?(?=[ \t]*:))[ \t]*:?[ \t]*";
        // 箱号/件号说明标签（常见于外箱/装箱贴，正文里常与号码分作表格上下两行，因此不默认作为同行前缀拼进流水号）
        private const string CartonFieldLabel = @"(?:(?:CARTON|CTN|BOX)[ \t]*(?:NO\.?|NUMBER|#)?|箱号|件号)[ \t]*:?[ \t]*";
        private const string SerialLabel =
            @"(?:(?:编辑内容|更改内容|修改内容)[ \t]*:[ \t]*)?(?:(?:流水号(?:范围|由)?|序列号(?:范围|由)?|起始码|" + CartonFieldLabel + @")[ \t]*:?[ \t]*(?<prefix>" + InlineSerialPrefix + @")?|(?<prefix>" + InlineSerialPrefix + @"))";
        private static readonly Regex Po = Pattern(PoLabel);
        private static readonly Regex NextField = Pattern(PoLabel + "|" + ProdDateLabel + "|" + LotLabel + "|" + OtherField);
        // 核对字段值截断规则：遇到下一字段、表头标签、流水号标签或常见分隔标点即止，避免吞掉同行后续说明导致漏检。
        private static readonly Regex PoValueStop = Pattern(
            PoLabel + "|" + ProdDateLabel + "|" + LotLabel + "|" + KnownTableHeaderStop + "|" + OtherField + "|" + InlineSerialPrefix + "|" + CartonFieldLabel +
            @"|(?:流水号|序列号|更改内容|修改内容|编辑内容|字体|字号|一式)|[,，;；。()（）]");
        // 真实 PO / 客户订单号至少包含一位数字，长度 3～25，排除 NONE / N/A / TBD 等纯英文占位词。
        private static readonly Regex PoValue = Pattern(@"^(?=.*[0-9])[A-Z0-9][A-Z0-9 /-]{1,23}[A-Z0-9]$");
        // 生产日期值：允许常见点/杠/斜杠/年月日写法，至少包含两位数字且排除 N/A / NONE / TBD。
        private static readonly Regex ProdDateValue = Pattern(@"^(?!(?:N/?A|NONE|TBD)$)(?=.*[0-9].*[0-9])[A-Z0-9][A-Z0-9 ./\-年月日]{1,28}[A-Z0-9日]$");
        // 批号值：兼容数字+字母（如 2BXII、202612A）、纯字母数字混合批号，排除 N/A / NONE / TBD 等占位词。
        private static readonly Regex LotValue = Pattern(@"^(?!(?:N/?A|NONE|TBD|NA)$)[A-Z0-9][A-Z0-9._/-]{0,22}[A-Z0-9]$");
        private static readonly Regex WhitespaceToken = new Regex(@"\S+", RegexOptions.Compiled);
        private static readonly Regex KnownTableHeaderStopRegex = Pattern("^" + KnownTableHeaderStop + "$");
        private static readonly InfoFieldSpec PoFieldSpec = new InfoFieldSpec(
            "PO",
            Po,
            Po,
            PoValue);
        private static readonly InfoFieldSpec[] AdditionalCheckSpecs =
        {
            new InfoFieldSpec("生产日期", Pattern(ProdDateLabel), Pattern(ProdDateLabel), ProdDateValue, collapseSpaces: true),
            new InfoFieldSpec("批号", Pattern(LotLabel), Pattern(LotLabel), LotValue)
        };
        private static readonly Regex Interference = Pattern("^(?:" + PoLabel + "|" + ProdDateLabel + "|" + LotLabel + "|" + OtherField + ")");
        private static readonly Regex Serial = Pattern("^" + SerialLabel);
        private static readonly Regex TrailingInlinePrefix = Pattern(@"(?<![A-Z0-9_/-])(" + InlineSerialPrefix + @")$");
        private static readonly Regex PrefixedRange = Pattern(
            @"(?<![A-Z0-9_/-])(?<firstPrefix>" + InlineSerialPrefix + @")?(?<first>" + Code +
            @")[ \t]*(?:" + RangeSeparator + @"|-)[ \t]*(?<lastPrefix>" + InlineSerialPrefix +
            @")(?<last>" + Code + @")(?![A-Z0-9_/-])");
        private static readonly Regex ExplicitRange = Pattern(@"(?<![A-Z0-9_/-])(" + Code + @")[ \t]*" + RangeSeparator + @"[ \t]*(" + Code + @")(?![A-Z0-9_/-])");
        private static readonly Regex DashedRange = Pattern(@"(?<![A-Z0-9_/-])" + Code + @"(?:[ \t]*-[ \t]+" + Code + @"|[ \t]+-[ \t]*" + Code + @")?(?![A-Z0-9_/-])");
        private static readonly Regex MeasurementUnitAfter = Pattern(@"^[ \t]*(?:\.[0-9]+[ \t]*)?(?:(?:V~?|VAC|VDC|HZ|W|KW|A|MA|MM|CM|KG|G|L|ML|BAR|MPA|KPA|PSI|RPM)\b|(?:℃|℉|°[ \t]*[CF])(?![A-Z0-9]))");
        private static readonly Regex NumberWithMeasurementUnit = Pattern(@"^[0-9]+(?:V|VAC|VDC|HZ|W|KW|A|MA|MM|CM|KG|G|L|ML|BAR|MPA|KPA|PSI|RPM)$");
        private static readonly Regex EmbeddedSerialAnchor = Pattern(@"(?<![A-Z0-9_/-])(?:流水号(?:范围|由)?|序列号(?:范围|由)?|起始码|" + CartonFieldLabel + "|" + InlineSerialPrefix + ")");
        private static readonly Regex SingleCode = Pattern("^" + Code + "$");
        private static readonly Regex SerialFragment = Pattern(@"\A" + Code +
            @"(?:-|[ \t]*" + RangeSeparator + @"[ \t]*(?:" + Code + @"-?)?)?\z");
        private static readonly Regex Date = Pattern(@"^(?:[0-9]{4}[-/][0-9]{1,2}[-/][0-9]{1,2}|[0-9]{1,2}[-/][0-9]{1,2}[-/][0-9]{4})$");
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
                    // 排除铭牌中的小数范围（如 "00.0~95.0℃"、"0.5~2.5"）及带物理/电气单位的显式范围（如 "0~95℃"、"220~240V"、"220V~240V"）。
                    string first = match.Groups[1].Value;
                    string last = match.Groups[2].Value;
                    if (IsDecimalRangeFragment(line, match) || IsMeasurementRangeEndpoints(first, last))
                        continue;
                    string trailing = line.Substring(match.Index + match.Length);
                    if (MeasurementUnitAfter.IsMatch(trailing))
                        continue;
                    string detected = linePrefix ?? ExtractPrefixBefore(line, match.Index);
                    AddRange(first, last, ranges, rangePrefixes, detected);
                    MaskRange(remaining, match);
                }

                line = remaining.ToString();
                foreach (Match match in DashedRange.Matches(line))
                {
                    string value = match.Value;
                    if (value.Length > 257 || Date.IsMatch(value) || IsDecimalRangeFragment(line, match))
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
                    item.Width == tailWidth && !item.IsUnpadded && IsFixedNonDigitSuffix(item.Suffix));
                // 兼容不补零自然数号段（如箱号 1-100 到 100-100 / 1/100 到 100/100），不受固定补零宽度限制。
                if (result.Selected == null)
                {
                    result.Selected = result.Suggestions.SingleOrDefault(item => item.IsUnpadded);
                }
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
            var left = ReadFieldFromText(body, PoFieldSpec);
            var right = ReadFieldFromText(instructions, PoFieldSpec);
            var result = BuildPoResult(left, right, regionsVerified, isAutoSplit: false);
            var extras = new List<PitStopInfoFieldCheckResult>();
            foreach (var spec in AdditionalCheckSpecs)
            {
                var lExtra = ReadFieldFromText(body, spec);
                var rExtra = ReadFieldFromText(instructions, spec);
                var item = BuildInfoFieldResult(spec.FieldName, lExtra, rExtra, regionsVerified, isAutoSplit: false);
                if (item.HasDetected)
                    extras.Add(item);
            }
            result.AdditionalChecks = extras;
            return result;
        }

        /// <summary>
        /// 综合分析页面 PO / Cust. Order No. / 生产日期 / 批号：
        /// 1. 已手动框选或有人工 OCR 时按双区严格比对；
        /// 2. 未手动框选时先全页扫描是否存在待核对字段标签：全页均无则隐藏；
        /// 3. 检出字段时若存在明确的正文/说明分界锚点则自动双区（含表格上下对齐单元格）比对，否则提醒人工框选。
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
                if (ocrBody != null || ocrInstructions != null)
                {
                    string bodyText = ocrBody ?? string.Join("\n", lines.Where(line => bodyRegion.Contains(line.Bounds)).Select(line => line.Text));
                    string instText = ocrInstructions ?? string.Join("\n", lines.Where(line => instructionRegion.Contains(line.Bounds)).Select(line => line.Text));
                    return ComparePo(bodyText, instText, regionsValid);
                }

                var selectedBodyLines = lines.Where(line => bodyRegion.Contains(line.Bounds)).ToList();
                var selectedInstLines = lines.Where(line => instructionRegion.Contains(line.Bounds)).ToList();
                return CompareRegionLines(selectedBodyLines, selectedInstLines, regionsValid, isAutoSplit: false);
            }

            // 未手动框选：先检查整页是否确实出现任何 PO / Cust. Order No. / 生产日期 / 批号 标签，避免干扰无标签稿件。
            var poFull = ReadFieldFromLines(lines, PoFieldSpec);
            var additionalFull = AdditionalCheckSpecs
                .Select(spec => (Spec: spec, Scan: ReadFieldFromLines(lines, spec)))
                .Where(x => x.Scan.HasLabel)
                .ToList();
            if (!poFull.HasLabel && additionalFull.Count == 0)
            {
                return new PitStopPoResult
                {
                    Status = PitStopPoStatus.NotDetected,
                    BodyValues = Array.Empty<string>(),
                    InstructionValues = Array.Empty<string>(),
                    HasDetectedPo = false,
                    AdditionalChecks = Array.Empty<PitStopInfoFieldCheckResult>()
                };
            }

            // 全页检出字段：若存在明确的更改说明分界线（支持上下分栏与左右分栏），自动双区比对（兼容表格列上下单元格）。
            var split = ResolveProductRegionSplit(
                lines.Select(l => (l.Text, l.Bounds)).ToList(),
                instructionAnchors);

            if (split.HasSplit)
            {
                var bodyLines = lines.Where(line => split.IsProduct(line.Bounds)).ToList();
                var instLines = lines.Where(line => !split.IsProduct(line.Bounds)).ToList();
                return CompareRegionLines(bodyLines, instLines, regionsVerified: true, isAutoSplit: true);
            }

            // 页面有待核对信息但无明确分界线：宁可提醒不漏检，要求人工框选核对。
            return new PitStopPoResult
            {
                Status = poFull.HasLabel ? PitStopPoStatus.NeedsReview : PitStopPoStatus.NotDetected,
                BodyValues = Array.Empty<string>(),
                InstructionValues = poFull.HasLabel ? poFull.Values : Array.Empty<string>(),
                HasDetectedPo = poFull.HasLabel,
                IsAutoSplit = false,
                AdditionalChecks = additionalFull.Select(item => new PitStopInfoFieldCheckResult
                {
                    FieldName = item.Spec.FieldName,
                    Status = PitStopPoStatus.NeedsReview,
                    BodyValues = Array.Empty<string>(),
                    InstructionValues = item.Scan.Values,
                    HasDetected = true,
                    IsAutoSplit = false
                }).ToArray()
            };
        }

        private static PitStopPoResult CompareRegionLines(
            IReadOnlyList<PitStopPdfTextLine> bodyLines,
            IReadOnlyList<PitStopPdfTextLine> instLines,
            bool regionsVerified,
            bool isAutoSplit)
        {
            var normBodyLines = NormalizeSameRowLines(bodyLines);
            var normInstLines = NormalizeSameRowLines(instLines);

            var leftPo = ReadFieldFromLines(normBodyLines, PoFieldSpec);
            var rightPo = ReadFieldFromLines(normInstLines, PoFieldSpec);
            leftPo = TryMatchUnlabeledBodyValue(normBodyLines, leftPo, rightPo, PoFieldSpec);
            var result = BuildPoResult(leftPo, rightPo, regionsVerified, isAutoSplit);

            var extras = new List<PitStopInfoFieldCheckResult>();
            foreach (var spec in AdditionalCheckSpecs)
            {
                var lExtra = ReadFieldFromLines(normBodyLines, spec);
                var rExtra = ReadFieldFromLines(normInstLines, spec);
                lExtra = TryMatchUnlabeledBodyValue(normBodyLines, lExtra, rExtra, spec);
                var item = BuildInfoFieldResult(spec.FieldName, lExtra, rExtra, regionsVerified, isAutoSplit);
                if (item.HasDetected)
                    extras.Add(item);
            }
            result.AdditionalChecks = extras;
            return result;
        }

        private static (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) TryMatchUnlabeledBodyValue(
            IReadOnlyList<PitStopPdfTextLine> bodyLines,
            (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) left,
            (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) right,
            InfoFieldSpec spec)
        {
            // 若成品正文区印了完整值但字段标签（如 PO NO.:）在模板中已转曲，只出现说明区里的精确值时也视为两区核对一致。
            if (left.HasLabel || left.Values.Count > 0 || right.Ambiguous || right.Values.Count != 1)
                return left;

            string expected = right.Values[0];
            if (!spec.ValueValidator.IsMatch(NormalizeFieldCompare(expected)))
                return left;

            if (!TryFindUnlabeledValueInLines(bodyLines, expected, spec.CollapseSpaces, out string matchedText))
                return left;

            return (new[] { matchedText }, false, true);
        }

        private static bool TryFindUnlabeledValueInLines(
            IReadOnlyList<PitStopPdfTextLine> lines,
            string expectedValue,
            bool collapseSpaces,
            out string matchedText)
        {
            matchedText = null;
            if (lines == null || string.IsNullOrWhiteSpace(expectedValue))
                return false;

            string targetCanon = NormalizeFieldCompare(expectedValue);
            if (targetCanon.Length < 3)
                return false;

            string escaped = Regex.Escape(targetCanon);
            if (collapseSpaces)
                escaped = escaped.Replace("\\ ", "\\s+");
            var tokenPattern = Pattern(@"(?<![A-Z0-9_.*×/-])" + escaped + @"(?![A-Z0-9_.*×/-])");

            foreach (var line in lines)
            {
                string norm = NormalizeFieldCompare(line.Text ?? "");
                if (norm.Length == 0)
                    continue;
                if (tokenPattern.IsMatch(norm))
                {
                    matchedText = expectedValue.Trim();
                    return true;
                }
            }
            return false;
        }

        private static PitStopPoResult BuildPoResult(
            (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) left,
            (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) right,
            bool regionsVerified,
            bool isAutoSplit)
        {
            var item = BuildInfoFieldResult("PO", left, right, regionsVerified, isAutoSplit);
            return new PitStopPoResult
            {
                Status = item.Status,
                BodyValues = item.BodyValues,
                InstructionValues = item.InstructionValues,
                HasDetectedPo = item.HasDetected,
                IsAutoSplit = isAutoSplit
            };
        }

        private static PitStopInfoFieldCheckResult BuildInfoFieldResult(
            string fieldName,
            (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) left,
            (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) right,
            bool regionsVerified,
            bool isAutoSplit)
        {
            var result = new PitStopInfoFieldCheckResult
            {
                FieldName = fieldName,
                BodyValues = left.Values,
                InstructionValues = right.Values,
                HasDetected = left.HasLabel || right.HasLabel,
                IsAutoSplit = isAutoSplit
            };

            if (!regionsVerified || left.Ambiguous || right.Ambiguous)
                result.Status = PitStopPoStatus.NeedsReview;
            else if (left.Values.Count == 1 && right.Values.Count == 1)
            {
                result.Status = NormalizeFieldCompare(left.Values[0]) == NormalizeFieldCompare(right.Values[0])
                    ? PitStopPoStatus.Consistent : PitStopPoStatus.Mismatch;
            }
            else if (left.Values.Count == 1 || right.Values.Count == 1)
                result.Status = PitStopPoStatus.SingleSideOnly;
            else
                result.Status = PitStopPoStatus.NotDetected;

            return result;
        }

        private static string NormalizeFieldCompare(string value) =>
            CollapseSpaces(NormalizeWidth(value ?? "")).ToUpperInvariant();

        private static string CollapseSpaces(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";
            var sb = new StringBuilder(value.Length);
            bool prevSpace = false;
            foreach (char c in value.Trim())
            {
                if (char.IsWhiteSpace(c))
                {
                    if (!prevSpace)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                }
                else
                {
                    sb.Append(c);
                    prevSpace = false;
                }
            }
            return sb.ToString();
        }

        public static bool CanAutoCopy(bool enabled, bool sourceVerified, bool pageMappingConfirmed,
            bool actionVerified, bool serialConfirmed) =>
            enabled && sourceVerified && pageMappingConfirmed && actionVerified && serialConfirmed;

        private static readonly Regex CodeToken = Pattern(@"(?<![A-Z0-9_/-])(" + Code + @")(?![A-Z0-9_/-])");
        private static readonly Regex LabeledProductCode = Pattern(
            @"(?<![A-Z0-9_/-])(?<prefix>" + InlineSerialPrefix + @")(?<code>" + Code + @")(?![A-Z0-9_/-])");

        internal static string FindProductSerialPrefix(IReadOnlyList<PitStopPdfTextLine> lines, string firstCode,
            RectangleF bodyRegion, RectangleF instructionRegion, IEnumerable<string> instructionAnchors,
            bool allowWithoutSplit = false)
        {
            if (lines == null || lines.Count == 0 || string.IsNullOrWhiteSpace(firstCode))
                return null;

            IReadOnlyList<PitStopPdfTextLine> productLines = GetProductLines(lines, bodyRegion, instructionRegion, instructionAnchors,
                out bool hasSplit, anchorTolerance: 0f);
            if (!hasSplit)
            {
                if (!allowWithoutSplit)
                    return null;
                productLines = FilterOutTemplateNoteLines(lines);
            }

            string normalizedCode = NormalizeWidth(firstCode);
            string detected = MatchProductSerialPrefix(productLines, normalizedCode, instructionRegion);
            if (!string.IsNullOrEmpty(detected))
                return detected;

            // 若标签（如 S/N:）与首码被拆成同一水平行的多个文本片段，按行带拼接后再识别一次。
            var stitchedLines = StitchSameRowLines(productLines);
            return stitchedLines.Count > 0
                ? MatchProductSerialPrefix(stitchedLines, normalizedCode, instructionRegion)
                : null;
        }

        private static string MatchProductSerialPrefix(IReadOnlyList<PitStopPdfTextLine> productLines,
            string normalizedCode, RectangleF instructionRegion)
        {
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
            IEnumerable<string> instructionAnchors = null,
            string fallbackCanvasCode = null,
            bool allowWithoutSplit = false)
        {
            if (lines == null || lines.Count == 0 || serial == null)
                return null;

            IReadOnlyList<PitStopPdfTextLine> productLines = GetProductLines(lines, bodyRegion, instructionRegion, instructionAnchors,
                out bool hasSplit);
            bool effectiveProductArea = hasSplit;
            if (!hasSplit && allowWithoutSplit)
            {
                productLines = FilterOutTemplateNoteLines(lines);
                effectiveProductArea = true;
            }
            var match = MatchBestSerialStyle(productLines, serial, isFromProductArea: effectiveProductArea);
            if (match != null)
                return match;

            // 成品区若因字距较大将同一流水号拆成同高度相邻片段（如 "JN091UK01" + "100127000001"），按行带合并后再匹配。
            var stitchedLines = StitchSameRowLines(productLines);
            if (stitchedLines.Count > 0)
            {
                match = MatchBestSerialStyle(stitchedLines, serial, isFromProductArea: effectiveProductArea);
                if (match != null)
                    return match;
            }

            if (!string.IsNullOrWhiteSpace(fallbackCanvasCode))
            {
                var canvasLines = hasSplit ? productLines : FilterOutTemplateNoteLines(lines);
                var placeholderSerial = new PitStopSerialExtractResult
                {
                    FirstCode = fallbackCanvasCode.Trim(),
                    CopyableFirstCode = fallbackCanvasCode.Trim()
                };
                match = MatchBestSerialStyle(canvasLines, placeholderSerial, isFromProductArea: true);
                if (match != null)
                    return match;
                var canvasStitched = StitchSameRowLines(canvasLines);
                if (canvasStitched.Count > 0)
                {
                    match = MatchBestSerialStyle(canvasStitched, placeholderSerial, isFromProductArea: true);
                    if (match != null)
                        return match;
                }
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

        /// <summary>
        /// 双区核对成品正文区实印流水号与说明区解析首码是否一致：
        /// 当正文存在高度相似但位数/补零/旧码不一致的明文流水号（如正文 V2026100001 少 1 个 0 vs 说明 V20261000001）时，
        /// 明确报告歧义，避免静默按说明区放行或在改色阶段报误导性的“未找到可改色文字”。
        /// </summary>
        public static PitStopBodySerialCheckResult AnalyzeBodyFirstCode(
            IReadOnlyList<PitStopPdfTextLine> lines,
            PitStopSerialExtractResult serial,
            RectangleF bodyRegion,
            RectangleF instructionRegion,
            IEnumerable<string> instructionAnchors = null)
        {
            if (lines == null || lines.Count == 0 || serial == null || string.IsNullOrWhiteSpace(serial.CopyableFirstCode))
                return new PitStopBodySerialCheckResult { Status = PitStopBodySerialStatus.NotApplicable };

            var productLines = GetProductLines(lines, bodyRegion, instructionRegion, instructionAnchors,
                out bool hasSplit);
            if (!hasSplit || productLines.Count == 0)
                return new PitStopBodySerialCheckResult { Status = PitStopBodySerialStatus.NotApplicable };

            string expectedRaw = serial.CopyableFirstCode.Trim();
            string expectedNorm = NormalizeWidth(expectedRaw).ToUpperInvariant();
            var stitchedLines = StitchSameRowLines(productLines);

            if (ContainsExactCode(productLines, expectedNorm) || ContainsExactCode(stitchedLines, expectedNorm))
            {
                return new PitStopBodySerialCheckResult
                {
                    Status = PitStopBodySerialStatus.Consistent,
                    BodyCode = expectedRaw,
                    InstructionCode = expectedRaw
                };
            }

            string selectedPrefix = serial.Selected != null && !string.IsNullOrWhiteSpace(serial.Selected.Prefix)
                ? NormalizeWidth(serial.Selected.Prefix).ToUpperInvariant()
                : null;

            string bestBodyCode = FindBestBodyMismatchCode(productLines, expectedNorm, selectedPrefix, out int bestScore);
            string stitchedBodyCode = FindBestBodyMismatchCode(stitchedLines, expectedNorm, selectedPrefix, out int stitchedScore);
            if (stitchedScore > bestScore)
            {
                bestScore = stitchedScore;
                bestBodyCode = stitchedBodyCode;
            }

            if (bestScore > 0 && !string.IsNullOrWhiteSpace(bestBodyCode))
            {
                return new PitStopBodySerialCheckResult
                {
                    Status = PitStopBodySerialStatus.Mismatch,
                    BodyCode = bestBodyCode,
                    InstructionCode = expectedRaw
                };
            }

            return new PitStopBodySerialCheckResult
            {
                Status = PitStopBodySerialStatus.NotFound,
                InstructionCode = expectedRaw
            };
        }

        /// <summary>
        /// 按成品正文实印首码与参考号段构造可放行计数段（保留参考号段的号数、变化位宽与固定后缀）。
        /// </summary>
        public static PitStopSerialCounter BuildCounterFromBodyCode(
            string bodyCode,
            PitStopSerialCounter referenceCounter,
            int tailWidth = 4)
        {
            if (string.IsNullOrWhiteSpace(bodyCode))
                return null;

            string trimmed = NormalizeWidth(bodyCode).Trim();
            int safeWidth = tailWidth >= 3 && tailWidth <= 6 ? tailWidth : 4;
            long targetCount = referenceCounter != null && referenceCounter.Count >= 1 && referenceCounter.Count <= 100000
                ? referenceCounter.Count
                : 1;
            bool isUnpadded = referenceCounter?.IsUnpadded == true;
            int preferredWidth = referenceCounter != null && !isUnpadded &&
                referenceCounter.Width >= 1 && referenceCounter.Width <= 18
                ? referenceCounter.Width
                : safeWidth;

            if (referenceCounter != null && !string.IsNullOrEmpty(referenceCounter.Suffix) &&
                trimmed.Length > referenceCounter.Suffix.Length &&
                trimmed.EndsWith(referenceCounter.Suffix, StringComparison.OrdinalIgnoreCase))
            {
                int suffixStart = trimmed.Length - referenceCounter.Suffix.Length;
                int digitEnd = suffixStart;
                int digitStart = digitEnd;
                while (digitStart > 0 && IsDigit(trimmed[digitStart - 1]))
                    digitStart--;
                int runLen = digitEnd - digitStart;
                if (runLen > 0)
                {
                    int width = isUnpadded ? Math.Min(runLen, 18) : Math.Min(runLen, preferredWidth);
                    int numStart = digitEnd - width;
                    if (width > 0 && width <= 18 && long.TryParse(trimmed.Substring(numStart, width), NumberStyles.None,
                        CultureInfo.InvariantCulture, out long startVal))
                    {
                        return new PitStopSerialCounter(
                            trimmed.Substring(0, numStart),
                            trimmed.Substring(suffixStart),
                            width,
                            startVal,
                            startVal + targetCount - 1,
                            isUnpadded);
                    }
                }
            }

            var runs = new List<(int Start, int Length)>();
            for (int i = 0; i < trimmed.Length; )
            {
                if (!IsDigit(trimmed[i]))
                {
                    i++;
                    continue;
                }
                int runStart = i;
                while (i < trimmed.Length && IsDigit(trimmed[i]))
                    i++;
                runs.Add((runStart, i - runStart));
            }
            if (runs.Count == 0)
                return null;

            var targetRun = runs.LastOrDefault(r => r.Length >= preferredWidth);
            if (targetRun.Length == 0)
                targetRun = runs.LastOrDefault(r => r.Length >= safeWidth);
            if (targetRun.Length == 0)
                targetRun = runs[runs.Count - 1];

            int runEnd = targetRun.Start + targetRun.Length;
            int chosenWidth = isUnpadded ? Math.Min(targetRun.Length, 18) : Math.Min(targetRun.Length, preferredWidth);
            int chosenStart = runEnd - chosenWidth;
            if (chosenWidth <= 0 || chosenWidth > 18 || !long.TryParse(trimmed.Substring(chosenStart, chosenWidth),
                NumberStyles.None, CultureInfo.InvariantCulture, out long value))
            {
                return null;
            }

            return new PitStopSerialCounter(
                trimmed.Substring(0, chosenStart),
                trimmed.Substring(runEnd),
                chosenWidth,
                value,
                value + targetCount - 1,
                isUnpadded);
        }

        private static bool ContainsExactCode(IReadOnlyList<PitStopPdfTextLine> candidateLines, string expectedUpper)
        {
            if (candidateLines == null || candidateLines.Count == 0 || string.IsNullOrWhiteSpace(expectedUpper))
                return false;

            string pattern = $@"(?<![A-Z0-9]){Regex.Escape(expectedUpper)}(?![A-Z0-9])";
            foreach (var line in candidateLines)
            {
                if (string.IsNullOrWhiteSpace(line?.Text))
                    continue;
                string normalized = NormalizeWidth(line.Text).ToUpperInvariant();
                if (Regex.IsMatch(normalized, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)))
                    return true;
            }
            return false;
        }

        private static string FindBestBodyMismatchCode(
            IReadOnlyList<PitStopPdfTextLine> candidateLines,
            string expectedUpper,
            string selectedPrefixUpper,
            out int bestScore)
        {
            bestScore = 0;
            string bestRaw = null;
            if (candidateLines == null || candidateLines.Count == 0)
                return null;

            foreach (var line in candidateLines)
            {
                if (string.IsNullOrWhiteSpace(line?.Text))
                    continue;

                string normalizedLine = NormalizeWidth(line.Text).Trim();
                if (string.IsNullOrEmpty(normalizedLine))
                    continue;

                bool isSerialLabeled = Serial.IsMatch(normalizedLine);
                if (!isSerialLabeled && Interference.IsMatch(normalizedLine))
                    continue;

                string searchLine = isSerialLabeled ? Serial.Replace(normalizedLine, "", 1).Trim() : normalizedLine;
                foreach (Match tokenMatch in CodeToken.Matches(searchLine))
                {
                    string rawToken = tokenMatch.Groups[1].Value;
                    string tokenUpper = rawToken.ToUpperInvariant();
                    if (Date.IsMatch(tokenUpper) || !tokenUpper.Any(IsDigit))
                        continue;
                    if (string.Equals(tokenUpper, expectedUpper, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string trailing = searchLine.Substring(tokenMatch.Index + tokenMatch.Length);
                    if (MeasurementUnitAfter.IsMatch(trailing))
                        continue;

                    int score = ScoreBodyMismatchCandidate(tokenUpper, expectedUpper, selectedPrefixUpper, isSerialLabeled);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestRaw = rawToken;
                    }
                }
            }

            return bestRaw;
        }

        /// <summary>
        /// 在模板 PDF 正文中定位与目标首码同结构的旧占位流水号（如 Excel/新单给 GEG21012CI2636V1，而模板 PDF 正文里仍是旧批号 GEG21012BI8676V1）。
        /// 仅在候选唯一最高分时返回，若出现多个不同同分候选码则返回 null，防止误标其他字段。
        /// </summary>
        public static string FindCanvasPlaceholderCode(
            IReadOnlyList<PitStopPdfTextLine> lines,
            PitStopSerialExtractResult serial,
            RectangleF bodyRegion,
            RectangleF instructionRegion,
            IEnumerable<string> instructionAnchors = null)
        {
            if (lines == null || lines.Count == 0 || serial == null || string.IsNullOrWhiteSpace(serial.CopyableFirstCode))
                return null;

            var productLines = GetProductLines(lines, bodyRegion, instructionRegion, instructionAnchors,
                out bool hasSplit);
            IReadOnlyList<PitStopPdfTextLine> searchLines = hasSplit && productLines.Count > 0
                ? productLines
                : FilterOutTemplateNoteLines(lines);
            if (searchLines.Count == 0)
                return null;

            string expectedRaw = serial.CopyableFirstCode.Trim();
            string expectedNorm = NormalizeWidth(expectedRaw).ToUpperInvariant();
            var stitchedLines = StitchSameRowLines(searchLines);

            if (ContainsExactCode(searchLines, expectedNorm) || ContainsExactCode(stitchedLines, expectedNorm))
                return expectedRaw;

            string selectedPrefix = serial.Selected != null && !string.IsNullOrWhiteSpace(serial.Selected.Prefix)
                ? NormalizeWidth(serial.Selected.Prefix).ToUpperInvariant()
                : null;

            var scored = new Dictionary<string, (string Raw, int Score)>(StringComparer.OrdinalIgnoreCase);
            CollectCanvasPlaceholderCandidates(searchLines, expectedNorm, selectedPrefix, scored);
            CollectCanvasPlaceholderCandidates(stitchedLines, expectedNorm, selectedPrefix, scored);

            if (scored.Count == 0)
                return null;

            int maxScore = scored.Values.Max(v => v.Score);
            if (maxScore <= 0)
                return null;

            var winners = scored.Values.Where(v => v.Score == maxScore).ToList();
            // 同一旧占位码在画布上出现多处（如铭牌上下各 1 处）已按键去重为 1 条，允许一并标色；
            // 仅当存在两个及以上「不同内容」的同分候选码时视为歧义不猜。
            return winners.Count == 1 ? winners[0].Raw : null;
        }

        private static IReadOnlyList<PitStopPdfTextLine> FilterOutTemplateNoteLines(IReadOnlyList<PitStopPdfTextLine> lines)
        {
            var result = new List<PitStopPdfTextLine>(lines.Count);
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line?.Text))
                    continue;
                string normalized = NormalizeWidth(line.Text).Trim();
                if (IsTemplateNoteLine(normalized))
                    continue;
                result.Add(line);
            }
            return result;
        }

        private static bool IsTemplateNoteLine(string normalizedLine)
        {
            if (string.IsNullOrEmpty(normalizedLine))
                return true;
            if (Serial.IsMatch(normalizedLine))
                return false;
            return normalizedLine.IndexOf("需要更换", StringComparison.Ordinal) >= 0 ||
                   normalizedLine.IndexOf("根据每张单", StringComparison.Ordinal) >= 0 ||
                   normalizedLine.IndexOf("按订单", StringComparison.Ordinal) >= 0 ||
                   normalizedLine.IndexOf("字体", StringComparison.Ordinal) >= 0 ||
                   normalizedLine.IndexOf("尺寸", StringComparison.Ordinal) >= 0 ||
                   normalizedLine.IndexOf("过塑", StringComparison.Ordinal) >= 0 ||
                   normalizedLine.IndexOf("张贴位置", StringComparison.Ordinal) >= 0;
        }

        private static void CollectCanvasPlaceholderCandidates(
            IReadOnlyList<PitStopPdfTextLine> candidateLines,
            string expectedUpper,
            string selectedPrefixUpper,
            Dictionary<string, (string Raw, int Score)> scored)
        {
            if (candidateLines == null || candidateLines.Count == 0)
                return;

            foreach (var line in candidateLines)
            {
                if (string.IsNullOrWhiteSpace(line?.Text))
                    continue;

                string normalizedLine = NormalizeWidth(line.Text).Trim();
                if (string.IsNullOrEmpty(normalizedLine))
                    continue;

                bool isSerialLabeled = Serial.IsMatch(normalizedLine);
                if (!isSerialLabeled && Interference.IsMatch(normalizedLine))
                    continue;

                string searchLine = isSerialLabeled ? Serial.Replace(normalizedLine, "", 1).Trim() : normalizedLine;
                foreach (Match tokenMatch in CodeToken.Matches(searchLine))
                {
                    string rawToken = tokenMatch.Groups[1].Value;
                    string tokenUpper = rawToken.ToUpperInvariant();
                    if (tokenUpper.Length < 5 || Date.IsMatch(tokenUpper) || !tokenUpper.Any(IsDigit))
                        continue;
                    if (string.Equals(tokenUpper, expectedUpper, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string trailing = searchLine.Substring(tokenMatch.Index + tokenMatch.Length);
                    if (MeasurementUnitAfter.IsMatch(trailing))
                        continue;

                    int score = ScoreCanvasPlaceholderCandidate(tokenUpper, expectedUpper, selectedPrefixUpper, isSerialLabeled);
                    if (score <= 0)
                        continue;

                    if (!scored.TryGetValue(tokenUpper, out var existing) || score > existing.Score)
                        scored[tokenUpper] = (rawToken, score);
                }
            }
        }

        private static int ScoreCanvasPlaceholderCandidate(
            string tokenUpper,
            string expectedUpper,
            string selectedPrefixUpper,
            bool isSerialLabeled)
        {
            int strictScore = ScoreBodyMismatchCandidate(tokenUpper, expectedUpper, selectedPrefixUpper, isSerialLabeled);
            if (strictScore > 0)
                return strictScore;

            if (!SameCharClassPattern(tokenUpper, expectedUpper))
                return 0;

            bool expectedHasLetters = expectedUpper.Any(IsAsciiLetter);
            bool tokenHasLetters = tokenUpper.Any(IsAsciiLetter);
            if (expectedHasLetters != tokenHasLetters)
                return 0;

            int commonPrefix = CommonPrefixLength(tokenUpper, expectedUpper);
            int commonSuffix = CommonSuffixLength(tokenUpper, expectedUpper);
            CountLetterDifferences(tokenUpper, expectedUpper, out int letterTotal, out int letterDiffs);

            if (isSerialLabeled && tokenUpper.Length >= 5)
                return 84;

            if (expectedUpper.Length >= 6 &&
                (commonPrefix >= 3 || commonSuffix >= 2) &&
                commonPrefix + commonSuffix >= 4 &&
                letterDiffs <= Math.Max(2, letterTotal / 3))
            {
                return 82;
            }

            return 0;
        }

        private static bool SameCharClassPattern(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a.Length != b.Length || !IsCode(a) || !IsCode(b))
                return false;

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == b[i])
                    continue;
                if (IsDigit(a[i]) && IsDigit(b[i]))
                    continue;
                if (IsAsciiLetter(a[i]) && IsAsciiLetter(b[i]))
                    continue;
                return false;
            }
            return true;
        }

        private static int CommonSuffixLength(string a, string b)
        {
            int max = Math.Min(a.Length, b.Length);
            int count = 0;
            while (count < max && a[a.Length - 1 - count] == b[b.Length - 1 - count])
                count++;
            return count;
        }

        private static void CountLetterDifferences(string a, string b, out int totalLetters, out int diffLetters)
        {
            totalLetters = 0;
            diffLetters = 0;
            int len = Math.Min(a.Length, b.Length);
            for (int i = 0; i < len; i++)
            {
                if (IsAsciiLetter(a[i]) && IsAsciiLetter(b[i]))
                {
                    totalLetters++;
                    if (a[i] != b[i])
                        diffLetters++;
                }
            }
        }

        private static int ScoreBodyMismatchCandidate(
            string tokenUpper,
            string expectedUpper,
            string selectedPrefixUpper,
            bool isSerialLabeled)
        {
            bool expectedHasLetters = expectedUpper.Any(IsAsciiLetter);
            bool tokenHasLetters = tokenUpper.Any(IsAsciiLetter);
            if (expectedHasLetters != tokenHasLetters)
                return 0;

            int commonPrefixLen = CommonPrefixLength(tokenUpper, expectedUpper);
            if (!string.Equals(CollapseDigitRuns(tokenUpper), CollapseDigitRuns(expectedUpper), StringComparison.Ordinal))
            {
                // 兼容同形态换批号字母的旧占位码（如 GEG21012BI8676V1 vs GEG21012CI2636V1）
                if (SameCharClassPattern(tokenUpper, expectedUpper) && expectedUpper.Length >= 6)
                {
                    int commonSuffixLen = CommonSuffixLength(tokenUpper, expectedUpper);
                    CountLetterDifferences(tokenUpper, expectedUpper, out int letterTotal, out int letterDiffs);
                    if (letterDiffs <= Math.Max(2, letterTotal / 3) &&
                        ((commonPrefixLen >= 4 && commonSuffixLen >= 1) || (isSerialLabeled && commonPrefixLen >= 2)))
                    {
                        return 82;
                    }
                }
                return 0;
            }

            // 1. 最高置信：同一编号仅在前导/中间补零位数上有差异（例如正文 V2026100001 少 1 个 0 vs 说明 V20261000001）
            if (IsZeroPaddingDrift(tokenUpper, expectedUpper) &&
                (expectedHasLetters || isSerialLabeled || commonPrefixLen >= 4))
            {
                return 100;
            }

            // 2. 同形态占位码（例如旧单号 V2026090001 vs 新单号 V2026100001）
            if (SameShape(tokenUpper, expectedUpper))
            {
                if (isSerialLabeled ||
                    (expectedHasLetters && commonPrefixLen >= 3) ||
                    (!expectedHasLetters && expectedUpper.Length >= 6 && commonPrefixLen >= 4))
                {
                    return 85;
                }
            }

            // 3. 共享长前缀且总长度接近的编号（例如位数与尾号同时变动）
            if (Math.Abs(tokenUpper.Length - expectedUpper.Length) <= 2 &&
                (commonPrefixLen >= 5 ||
                 (!string.IsNullOrEmpty(selectedPrefixUpper) && selectedPrefixUpper.Length >= 4 &&
                  tokenUpper.StartsWith(selectedPrefixUpper, StringComparison.Ordinal) &&
                  tokenUpper.Length >= selectedPrefixUpper.Length + 2)))
            {
                return 80;
            }

            // 4. 正文显式带 S/N / Serial No. 标签且结构骨架一致
            if (isSerialLabeled && tokenUpper.Length >= 4 && Math.Abs(tokenUpper.Length - expectedUpper.Length) <= 3)
                return 75;

            return 0;
        }

        private static bool IsZeroPaddingDrift(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a.Length == b.Length)
                return false;
            if (a.Length < 4 || b.Length < 4 || Math.Abs(a.Length - b.Length) > 3)
                return false;

            string shorter = a.Length < b.Length ? a : b;
            string longer = a.Length < b.Length ? b : a;

            // 先从右往左对齐公共后缀，再从左往右对齐公共前缀，确保多余的 '0' 位于数字段的前导/内部而非尾部乘 10
            int suffix = 0;
            while (suffix < shorter.Length &&
                shorter[shorter.Length - 1 - suffix] == longer[longer.Length - 1 - suffix])
            {
                suffix++;
            }

            int maxPrefix = shorter.Length - suffix;
            int prefix = 0;
            while (prefix < maxPrefix && shorter[prefix] == longer[prefix])
                prefix++;

            if (prefix + suffix != shorter.Length)
                return false;

            int extraStart = prefix;
            int extraLen = longer.Length - shorter.Length;
            for (int i = 0; i < extraLen; i++)
            {
                if (longer[extraStart + i] != '0')
                    return false;
            }

            // 多余的 '0' 后面必须紧跟数字（保证是补零差异，而非 KS-20 与 KS-200 的数量级差异）
            int afterExtra = extraStart + extraLen;
            return afterExtra < longer.Length && IsDigit(longer[afterExtra]);
        }

        private static string CollapseDigitRuns(string text)
        {
            var sb = new StringBuilder(text.Length);
            bool inDigits = false;
            foreach (char ch in text)
            {
                if (IsDigit(ch))
                {
                    if (!inDigits)
                    {
                        sb.Append('#');
                        inDigits = true;
                    }
                }
                else
                {
                    inDigits = false;
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }

        private static int CommonPrefixLength(string a, string b)
        {
            int max = Math.Min(a.Length, b.Length);
            int i = 0;
            while (i < max && a[i] == b[i])
                i++;
            return i;
        }

        private static bool IsMeasurementRangeEndpoints(string first, string last)
        {
            if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(last))
                return false;

            // 左端纯数字 + 右端紧贴物理单位（如 "220~240V"、"50~60Hz"、"10~50mm"）
            if (first.All(IsDigit) && NumberWithMeasurementUnit.IsMatch(last))
                return true;

            // 两端均紧贴物理单位且非补零流水号（如 "220V~240V"、"50Hz~60Hz"，避免误伤 "0001V~0036V"）
            if (!first.StartsWith("0", StringComparison.Ordinal) &&
                !last.StartsWith("0", StringComparison.Ordinal) &&
                NumberWithMeasurementUnit.IsMatch(first) &&
                NumberWithMeasurementUnit.IsMatch(last))
            {
                return true;
            }

            return false;
        }

        private static bool IsDecimalRangeFragment(string line, Match match)
        {
            if (string.IsNullOrEmpty(line) || match == null || match.Length <= 0)
                return false;

            // 左端点紧跟在小数点后（例如 "00.0~95.0℃" 中被截成 ".0~95"）
            if (IsDigit(match.Value[0]) && match.Index >= 2 &&
                line[match.Index - 1] == '.' && IsDigit(line[match.Index - 2]))
                return true;

            // 右端点紧跟小数部分（例如 "0~95.0℃" 中匹配到 "0~95" 后紧跟 ".0"）
            int after = match.Index + match.Length;
            if (IsDigit(match.Value[match.Value.Length - 1]) && after + 1 < line.Length &&
                line[after] == '.' && IsDigit(line[after + 1]))
                return true;

            return false;
        }

        private static bool IsAsciiLetter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        internal enum ProductSplitMode
        {
            None,
            TopProductBottomInstruction,
            LeftProductRightInstruction,
            RightProductLeftInstruction
        }

        internal readonly struct ProductRegionSplit
        {
            public ProductSplitMode Mode { get; }
            public float Boundary { get; }
            public bool HasSplit => Mode != ProductSplitMode.None;

            public ProductRegionSplit(ProductSplitMode mode, float boundary)
            {
                Mode = mode;
                Boundary = boundary;
            }

            public bool IsProduct(RectangleF bounds, float tolerance = 0.01f) => Mode switch
            {
                ProductSplitMode.TopProductBottomInstruction => bounds.Bottom <= Boundary + tolerance,
                ProductSplitMode.LeftProductRightInstruction => bounds.Right <= Boundary - tolerance,
                ProductSplitMode.RightProductLeftInstruction => bounds.Left >= Boundary + tolerance,
                _ => true
            };
        }

        /// <summary>
        /// 自动识别稿件的成品区与客户修改说明区分界：
        /// 兼容「上成品/下说明」、「左成品/右说明」（如 METRO/makro 竖版贴纸）与「右成品/左说明」。
        /// </summary>
        internal static ProductRegionSplit ResolveProductRegionSplit(
            IReadOnlyList<(string Text, RectangleF Bounds)> lines,
            IEnumerable<string> instructionAnchors)
        {
            if (lines == null || lines.Count == 0 || instructionAnchors == null)
                return default;

            string[] normalizedAnchors = instructionAnchors
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(a => a.Normalize(NormalizationForm.FormKC))
                .ToArray();
            if (normalizedAnchors.Length == 0)
                return default;

            var anchorLines = lines
                .Where(line =>
                {
                    if (string.IsNullOrWhiteSpace(line.Text))
                        return false;
                    string norm = line.Text.Normalize(NormalizationForm.FormKC);
                    return normalizedAnchors.Any(keyword =>
                        norm.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0);
                })
                .ToList();

            if (anchorLines.Count == 0)
                return default;

            float anchorTop = anchorLines.Min(l => l.Bounds.Top);
            float anchorLeft = anchorLines.Min(l => l.Bounds.Left);
            float anchorRight = anchorLines.Max(l => l.Bounds.Right);

            // 1. 判别「左成品、右说明」：说明区锚点整体偏右（>= 0.30），且其左侧存在明显跨过锚点顶边向下延伸的成品文字块
            if (anchorLeft >= 0.30f)
            {
                int leftBelowAnchor = lines.Count(l =>
                    l.Bounds.Right <= anchorLeft - 0.02f &&
                    l.Bounds.Bottom > anchorTop + 0.05f);
                int leftAboveAnchor = lines.Count(l =>
                    l.Bounds.Right <= anchorLeft - 0.02f &&
                    l.Bounds.Top <= anchorTop + 0.05f);
                if (leftBelowAnchor >= 2 && leftAboveAnchor >= 1)
                    return new ProductRegionSplit(ProductSplitMode.LeftProductRightInstruction, anchorLeft);
            }

            // 2. 判别「右成品、左说明」：说明区锚点整体偏左（<= 0.65），右侧存在跨过锚点顶边向下延伸的成品文字块
            if (anchorRight <= 0.65f)
            {
                int rightBelowAnchor = lines.Count(l =>
                    l.Bounds.Left >= anchorRight + 0.02f &&
                    l.Bounds.Bottom > anchorTop + 0.05f);
                int rightAboveAnchor = lines.Count(l =>
                    l.Bounds.Left >= anchorRight + 0.02f &&
                    l.Bounds.Top <= anchorTop + 0.05f);
                int aboveAnchors = lines.Count(l =>
                    l.Bounds.Left < anchorRight + 0.02f &&
                    l.Bounds.Bottom <= anchorTop - 0.02f);
                if (rightBelowAnchor >= 2 && rightAboveAnchor >= 1 && aboveAnchors == 0)
                    return new ProductRegionSplit(ProductSplitMode.RightProductLeftInstruction, anchorRight);
            }

            // 3. 默认「上成品、下说明」
            if (anchorTop > 0.15f)
                return new ProductRegionSplit(ProductSplitMode.TopProductBottomInstruction, anchorTop);

            return default;
        }

        private static List<PitStopPdfTextLine> GetProductLines(IReadOnlyList<PitStopPdfTextLine> lines,
            RectangleF bodyRegion, RectangleF instructionRegion, IEnumerable<string> instructionAnchors,
            out bool hasSplit, float anchorTolerance = 0.01f)
        {
            bool hasExplicitBody = !bodyRegion.IsEmpty;
            if (hasExplicitBody)
            {
                hasSplit = true;
                return lines.Where(line =>
                    bodyRegion.Contains(line.Bounds) &&
                    (instructionRegion.IsEmpty || !instructionRegion.Contains(line.Bounds))).ToList();
            }

            var split = ResolveProductRegionSplit(
                lines.Select(l => (l.Text, l.Bounds)).ToList(),
                instructionAnchors);
            hasSplit = split.HasSplit;
            return hasSplit
                ? lines.Where(line => split.IsProduct(line.Bounds, anchorTolerance)).ToList()
                : lines.ToList();
        }

        private static List<PitStopPdfTextLine> StitchSameRowLines(IReadOnlyList<PitStopPdfTextLine> sourceLines) =>
            StitchSameRowLinesCore(sourceLines, onlyCombinedRuns: true);

        private static IReadOnlyList<PitStopPdfTextLine> NormalizeSameRowLines(IReadOnlyList<PitStopPdfTextLine> sourceLines) =>
            StitchSameRowLinesCore(sourceLines, onlyCombinedRuns: false);

        private static List<PitStopPdfTextLine> StitchSameRowLinesCore(
            IReadOnlyList<PitStopPdfTextLine> sourceLines,
            bool onlyCombinedRuns)
        {
            var result = new List<PitStopPdfTextLine>();
            if (sourceLines == null || sourceLines.Count == 0)
                return result;
            if (sourceLines.Count == 1)
            {
                if (!onlyCombinedRuns)
                    result.Add(sourceLines[0]);
                return result;
            }

            var ordered = sourceLines
                .Where(line => !string.IsNullOrWhiteSpace(line.Text))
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
                {
                    if (!onlyCombinedRuns)
                        result.Add(group[0]);
                    continue;
                }

                group.Sort((a, b) => a.Bounds.Left.CompareTo(b.Bounds.Left));
                // 对同基线相邻片段做合并（兼容 CorelDRAW 混排不同字体导致的微弱基线错位，如 Arial 与微软雅黑相差 >0.5pt）。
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
                            result.Add(CombineRun(run));
                        else if (!onlyCombinedRuns)
                            result.Add(run[0]);
                        run = new List<PitStopPdfTextLine> { group[k] };
                    }
                }
                if (run.Count >= 2)
                    result.Add(CombineRun(run));
                else if (!onlyCombinedRuns)
                    result.Add(run[0]);
            }
            return result;
        }

        private static PitStopPdfTextLine CombineRun(List<PitStopPdfTextLine> run)
        {
            var sb = new StringBuilder();
            var bounds = run[0].Bounds;
            var spans = new List<PitStopPdfTextSpan>();
            for (int i = 0; i < run.Count; i++)
            {
                var item = run[i];
                string part = (item.Text ?? "").Trim();
                if (i > 0 && sb.Length > 0 && part.Length > 0)
                {
                    float gap = item.Bounds.Left - run[i - 1].Bounds.Right;
                    char prevEnd = sb[sb.Length - 1];
                    char nextStart = part[0];
                    bool punctBoundary = prevEnd == ':' || prevEnd == '：' || prevEnd == '.' || prevEnd == '-' ||
                        nextStart == '.' || nextStart == ':' || nextStart == '：' || nextStart == ',' || nextStart == '，';
                    if (gap > 0.0035f && !punctBoundary && !char.IsWhiteSpace(prevEnd) && !char.IsWhiteSpace(nextStart))
                        sb.Append(' ');
                }
                sb.Append(part);
                bounds = RectangleF.Union(bounds, item.Bounds);
                if (item.Spans != null && item.Spans.Count > 0)
                    spans.AddRange(item.Spans);
                else if (part.Length > 0 && !item.Bounds.IsEmpty)
                    spans.Add(new PitStopPdfTextSpan(part, item.Bounds, null, null));
            }
            return new PitStopPdfTextLine(sb.ToString(), bounds, spans);
        }

        private static readonly Regex StandaloneSerialLabel = Pattern(@"^(?:SERIAL(?:[ \t]+(?:NO\.?|NUMBER))?|S[/.]N\.?)[ \t]*:?$");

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
                        CharSpacingPt = span.CharSpacingPt,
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
                            CharSpacingPt = span.CharSpacingPt,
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

        private sealed class InfoFieldSpec
        {
            public InfoFieldSpec(string fieldName, Regex inlineLabel, Regex headerLabel, Regex valueValidator, bool collapseSpaces = false)
            {
                FieldName = fieldName;
                InlineLabel = inlineLabel;
                HeaderLabel = headerLabel;
                ValueValidator = valueValidator;
                CollapseSpaces = collapseSpaces;
            }

            public string FieldName { get; }
            public Regex InlineLabel { get; }
            public Regex HeaderLabel { get; }
            public Regex ValueValidator { get; }
            public bool CollapseSpaces { get; }
        }

        private static (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) ReadFieldFromText(string text, InfoFieldSpec spec)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool malformed = false;
            bool hasLabel = false;
            string[] lines = Lines(text ?? "");
            for (int index = 0; index < lines.Length; index++)
            {
                string line = NormalizeWidth(lines[index]);
                foreach (Match label in spec.InlineLabel.Matches(line))
                {
                    hasLabel = true;
                    int start = label.Index + label.Length;
                    var field = PoValueStop.Match(line, start);
                    int end = field.Success ? field.Index : line.Length;
                    string actual = lines[index].Substring(start, end - start).Trim();
                    bool explicitColon = label.Value.IndexOf(':') >= 0 || label.Value.IndexOf('号') >= 0 || label.Value.IndexOf('#') >= 0;
                    if (!field.Success && actual.Length == 0 && explicitColon && index + 1 < lines.Length &&
                        !PoValueStop.IsMatch(NormalizeWidth(lines[index + 1])))
                        actual = lines[index + 1].Trim();

                    RecordFieldValue(actual, spec, values, ref malformed);
                }
            }
            return (values.Values.ToArray(), malformed || values.Count > 1, hasLabel);
        }

        private static (IReadOnlyList<string> Values, bool Ambiguous, bool HasLabel) ReadFieldFromLines(
            IReadOnlyList<PitStopPdfTextLine> lines, InfoFieldSpec spec)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool malformed = false;
            bool hasLabel = false;
            if (lines == null || lines.Count == 0)
                return (Array.Empty<string>(), false, false);

            lines = NormalizeSameRowLines(lines);

            for (int index = 0; index < lines.Count; index++)
            {
                var currentLine = lines[index];
                string rawText = currentLine.Text ?? "";
                string normLine = NormalizeWidth(rawText);
                foreach (Match label in spec.HeaderLabel.Matches(normLine))
                {
                    hasLabel = true;
                    int start = label.Index + label.Length;
                    var field = PoValueStop.Match(normLine, start);
                    int end = field.Success ? field.Index : normLine.Length;
                    string inlineValue = rawText.Substring(start, end - start).Trim();
                    if (inlineValue.Length > 0)
                    {
                        RecordFieldValue(inlineValue, spec, values, ref malformed);
                        continue;
                    }

                    // 同行标签右侧无值时：支持表格型外箱贴按「表头正下方列对齐单元格」取值（如 Cust. Order No. / Production Date / Lot No.）。
                    if (TryExtractTableCellBelow(lines, index, label, out string cellValue))
                    {
                        RecordFieldValue(cellValue, spec, values, ref malformed);
                        continue;
                    }

                    // 无表格列单元格时：仅当显式写了冒号（如 "PO NO.:\n..."）且下一行有同列独立文本才回退；否则标为未取到正侧值（支持单侧提醒或待核对）。
                    bool explicitColon = label.Value.IndexOf(':') >= 0 || label.Value.IndexOf('号') >= 0 || label.Value.IndexOf('#') >= 0;
                    if (explicitColon && !field.Success && index + 1 < lines.Count &&
                        !PoValueStop.IsMatch(NormalizeWidth(lines[index + 1].Text)))
                    {
                        string nextVal = (lines[index + 1].Text ?? "").Trim();
                        RecordFieldValue(nextVal, spec, values, ref malformed);
                    }
                    else if (explicitColon)
                    {
                        malformed = true;
                    }
                }
            }
            return (values.Values.ToArray(), malformed || values.Count > 1, hasLabel);
        }

        private static void RecordFieldValue(string rawValue, InfoFieldSpec spec,
            Dictionary<string, string> values, ref bool malformed)
        {
            string actual = spec.CollapseSpaces ? CollapseSpaces(rawValue) : (rawValue ?? "").Trim();
            string canonical = NormalizeFieldCompare(actual);
            if (!spec.ValueValidator.IsMatch(canonical))
                malformed = true;
            if (actual.Length > 0 && !values.ContainsKey(canonical))
                values.Add(canonical, actual);
        }

        private static bool TryExtractTableCellBelow(
            IReadOnlyList<PitStopPdfTextLine> lines,
            int headerLineIndex,
            Match headerMatch,
            out string cellValue)
        {
            cellValue = null;
            var headerLine = lines[headerLineIndex];
            string rawHeader = headerLine.Text ?? "";
            RectangleF hb = headerLine.Bounds;
            if (hb.IsEmpty || rawHeader.Length == 0)
                return false;

            // 计算表头词组在该行里的精确水平范围：优先复用表头行 Spans 真实坐标并按相邻列中点限宽，
            // 防止多列合并表头用字符数线性插值时向左/右侵占邻列（如把 Measurement 列的 "CM)" 误算进 Lot No. 列）。
            ResolveHeaderColumnBounds(headerLine, headerMatch,
                out float hLeft, out float hRight, out float colLeftLimit, out float colRightLimit);
            float hWidth = Math.Max(0.01f, hRight - hLeft);
            float maxGap = Math.Max(0.065f, hb.Height * 4.5f);

            var candidatesBelow = new List<PitStopPdfTextLine>();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i == headerLineIndex)
                    continue;
                var cand = lines[i];
                if (cand.Bounds.IsEmpty || string.IsNullOrWhiteSpace(cand.Text))
                    continue;
                if (cand.Bounds.Top < hb.Top + hb.Height * 0.25f)
                    continue;
                if (cand.Bounds.Top - hb.Bottom > maxGap)
                    continue;
                if (cand.Bounds.Right < colLeftLimit - 0.045f || cand.Bounds.Left > colRightLimit + 0.045f)
                    continue;
                candidatesBelow.Add(cand);
            }
            if (candidatesBelow.Count == 0)
                return false;

            candidatesBelow.Sort((a, b) => a.Bounds.Top.CompareTo(b.Bounds.Top));
            float rowBandTolerance = Math.Max(0.014f, hb.Height * 0.85f);

            // 按纵坐标逐行带向下扫描：若邻列表头折行产生高于本列数据行的文字（如旁列 "Best Before" 折出的 "Date"），
            // 该行带在本列内没有对齐词，继续检查下一行带（如真正位于本列正下方的 "26.12.2026"），
            // 一旦在本列内命中对齐词或遇到新表头即停止，防止跨行误拾。
            int cursor = 0;
            while (cursor < candidatesBelow.Count)
            {
                float bandTop = candidatesBelow[cursor].Bounds.Top;
                var rowLines = new List<PitStopPdfTextLine>();
                while (cursor < candidatesBelow.Count &&
                       candidatesBelow[cursor].Bounds.Top - bandTop <= rowBandTolerance)
                {
                    rowLines.Add(candidatesBelow[cursor]);
                    cursor++;
                }
                rowLines.Sort((a, b) => a.Bounds.Left.CompareTo(b.Bounds.Left));

                var alignedTokens = new List<(float Left, string Text)>();
                foreach (var rowLine in rowLines)
                {
                    foreach (var token in TokenizeLineHorizontally(rowLine))
                    {
                        float tCenter = (token.Left + token.Right) * 0.5f;
                        float overlap = Math.Min(hRight, token.Right) - Math.Max(hLeft, token.Left);
                        float minW = Math.Max(0.002f, Math.Min(hWidth, token.Right - token.Left));
                        bool insideColumn = tCenter >= colLeftLimit && tCenter <= colRightLimit;
                        bool strongOverlap = overlap > 0f && overlap / minW >= 0.40f;
                        if (!insideColumn && !strongOverlap)
                            continue;
                        string normToken = NormalizeWidth(token.Text);
                        if (KnownTableHeaderStopRegex.IsMatch(normToken) || PoValueStop.IsMatch(normToken))
                            return false;
                        alignedTokens.Add((token.Left, token.Text));
                    }
                }

                if (alignedTokens.Count > 0)
                {
                    alignedTokens.Sort((a, b) => a.Left.CompareTo(b.Left));
                    cellValue = string.Join(" ", alignedTokens.Select(t => t.Text)).Trim();
                    return cellValue.Length > 0;
                }
            }

            return false;
        }

        private static void ResolveHeaderColumnBounds(
            PitStopPdfTextLine headerLine,
            Match headerMatch,
            out float hLeft,
            out float hRight,
            out float colLeftLimit,
            out float colRightLimit)
        {
            string rawHeader = headerLine.Text ?? "";
            RectangleF hb = headerLine.Bounds;
            hLeft = hb.Left + (headerMatch.Index / (float)rawHeader.Length) * hb.Width;
            hRight = hb.Left + ((headerMatch.Index + headerMatch.Length) / (float)rawHeader.Length) * hb.Width;
            colLeftLimit = hLeft - 0.015f;
            colRightLimit = hRight + 0.015f;

            if (headerLine.Spans == null || headerLine.Spans.Count <= 1)
                return;

            string compactSpans = string.Concat(headerLine.Spans.Select(s => RemoveWhitespace(s.Text)));
            string compactHeader = RemoveWhitespace(rawHeader);
            if (!string.Equals(compactSpans, compactHeader, StringComparison.Ordinal))
                return;

            int matchNonWsStart = CountNonWhitespace(rawHeader, 0, headerMatch.Index);
            int matchNonWsEnd = matchNonWsStart + CountNonWhitespace(rawHeader, headerMatch.Index, headerMatch.Length);
            if (matchNonWsEnd <= matchNonWsStart)
                return;

            float? matchedLeft = null;
            float? matchedRight = null;
            float? prevSpanRight = null;
            float? nextSpanLeft = null;
            int cursor = 0;
            foreach (var span in headerLine.Spans)
            {
                string st = span.Text ?? "";
                int spanNonWs = CountNonWhitespace(st, 0, st.Length);
                if (spanNonWs == 0 || span.Bounds.Width <= 0f)
                    continue;

                int spanStart = cursor;
                int spanEnd = cursor + spanNonWs;
                cursor = spanEnd;

                if (spanEnd <= matchNonWsStart)
                {
                    if (!prevSpanRight.HasValue || span.Bounds.Right > prevSpanRight.Value)
                        prevSpanRight = span.Bounds.Right;
                    continue;
                }

                if (spanStart >= matchNonWsEnd)
                {
                    if (!nextSpanLeft.HasValue || span.Bounds.Left < nextSpanLeft.Value)
                        nextSpanLeft = span.Bounds.Left;
                    continue;
                }

                int segStart = Math.Max(spanStart, matchNonWsStart) - spanStart;
                int segEnd = Math.Min(spanEnd, matchNonWsEnd) - spanStart;
                float segLeft = span.Bounds.Left + (segStart / (float)spanNonWs) * span.Bounds.Width;
                float segRight = span.Bounds.Left + (segEnd / (float)spanNonWs) * span.Bounds.Width;
                matchedLeft = matchedLeft.HasValue ? Math.Min(matchedLeft.Value, segLeft) : segLeft;
                matchedRight = matchedRight.HasValue ? Math.Max(matchedRight.Value, segRight) : segRight;
            }

            if (!matchedLeft.HasValue || !matchedRight.HasValue || matchedRight.Value <= matchedLeft.Value)
                return;

            hLeft = matchedLeft.Value;
            hRight = matchedRight.Value;
            colLeftLimit = hLeft - 0.015f;
            colRightLimit = hRight + 0.015f;
            if (prevSpanRight.HasValue && prevSpanRight.Value <= hLeft)
                colLeftLimit = Math.Max(colLeftLimit, (prevSpanRight.Value + hLeft) * 0.5f);
            if (nextSpanLeft.HasValue && nextSpanLeft.Value >= hRight)
                colRightLimit = Math.Min(colRightLimit, (hRight + nextSpanLeft.Value) * 0.5f);
        }

        private static string RemoveWhitespace(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (!char.IsWhiteSpace(text[i]))
                    sb.Append(text[i]);
            }
            return sb.ToString();
        }

        private static int CountNonWhitespace(string text, int start, int length)
        {
            if (string.IsNullOrEmpty(text) || length <= 0)
                return 0;
            int end = Math.Min(text.Length, start + length);
            int count = 0;
            for (int i = Math.Max(0, start); i < end; i++)
            {
                if (!char.IsWhiteSpace(text[i]))
                    count++;
            }
            return count;
        }

        private static IEnumerable<(float Left, float Right, string Text)> TokenizeLineHorizontally(PitStopPdfTextLine line)
        {
            string raw = line.Text ?? "";
            RectangleF bounds = line.Bounds;
            if (raw.Length == 0 || bounds.Width <= 0f)
                yield break;

            // 若是多 span 行且 span 间文本可对齐，优先按 span 坐标切片，否则按全行宽度线性比例切片。
            if (line.Spans != null && line.Spans.Count > 1 &&
                string.Equals(
                    string.Concat(line.Spans.Select(s => (s.Text ?? "").Trim())),
                    raw.Replace(" ", string.Empty).Trim(),
                    StringComparison.Ordinal))
            {
                foreach (var span in line.Spans)
                {
                    string st = span.Text ?? "";
                    if (st.Length == 0 || span.Bounds.Width <= 0f)
                        continue;
                    foreach (Match m in WhitespaceToken.Matches(st))
                    {
                        float l = span.Bounds.Left + (m.Index / (float)st.Length) * span.Bounds.Width;
                        float r = span.Bounds.Left + ((m.Index + m.Length) / (float)st.Length) * span.Bounds.Width;
                        yield return (l, r, m.Value);
                    }
                }
                yield break;
            }

            foreach (Match m in WhitespaceToken.Matches(raw))
            {
                float l = bounds.Left + (m.Index / (float)raw.Length) * bounds.Width;
                float r = bounds.Left + ((m.Index + m.Length) / (float)raw.Length) * bounds.Width;
                yield return (l, r, m.Value);
            }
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

        private static readonly Regex FractionSuffix = Pattern(@"\A[-/][1-9][0-9]*\z");

        private static List<PitStopSerialCounter> FindCounters(string first, string last)
        {
            var candidates = new List<PitStopSerialCounter>();
            if (first.Length != last.Length)
            {
                // 支持不补零自然数递增号段（如箱号 1-100 到 100-100、1/50 到 50/50、A1-100 到 A100-100）
                if (TryParseUnpaddedCounter(first, last, allowEqualLengthFraction: false, out var unpadded))
                    candidates.Add(unpadded);
                return candidates;
            }

            // 等长且不补零的箱号/份数范围（如 1-2 到 2-2、1-9 到 9-9、10-50 到 20-50）：
            // 后缀为固定总数（-[总数] 或 /[总数]）且起码无前导零时，直接视作不补零自然数递增，避免不足默认 4 位时误报“请确认实际变化位”。
            if (TryParseUnpaddedCounter(first, last, allowEqualLengthFraction: true, out var equalUnpadded))
            {
                candidates.Add(equalUnpadded);
                return candidates;
            }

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

        private static bool TryParseUnpaddedCounter(string first, string last, bool allowEqualLengthFraction,
            out PitStopSerialCounter counter)
        {
            counter = null;
            if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(last))
                return false;
            if (!allowEqualLengthFraction && first.Length >= last.Length)
                return false;
            if (allowEqualLengthFraction && first.Length != last.Length)
                return false;

            // 先从右侧找共同后缀，并保证后缀不能以数字开头（避免把数字切半）
            int suffixLen = 0;
            while (suffixLen < first.Length &&
                   first[first.Length - 1 - suffixLen] == last[last.Length - 1 - suffixLen])
            {
                suffixLen++;
            }
            while (suffixLen > 0 && IsDigit(first[first.Length - suffixLen]))
            {
                suffixLen--;
            }

            int firstBodyEnd = first.Length - suffixLen;
            int lastBodyEnd = last.Length - suffixLen;

            // 从左侧找共同前缀，如果切在数字中间则回退到整段数字起始位置
            int prefixLen = 0;
            int maxPrefix = Math.Min(firstBodyEnd, lastBodyEnd);
            while (prefixLen < maxPrefix && first[prefixLen] == last[prefixLen])
            {
                prefixLen++;
            }
            while (prefixLen > 0 && IsDigit(first[prefixLen - 1]))
            {
                prefixLen--;
            }

            string firstMid = first.Substring(prefixLen, firstBodyEnd - prefixLen);
            string lastMid = last.Substring(prefixLen, lastBodyEnd - prefixLen);
            if (firstMid.Length == 0 || lastMid.Length == 0 || firstMid.Length > 18 || lastMid.Length > 18)
                return false;
            if (!firstMid.All(IsDigit) || !lastMid.All(IsDigit))
                return false;
            // 不补零自然数不允许带前导零（如 "01" -> "100" 属于补零歧义，交人工确认）
            if ((firstMid.Length > 1 && firstMid[0] == '0') || (lastMid.Length > 1 && lastMid[0] == '0'))
                return false;

            if (!long.TryParse(firstMid, NumberStyles.None, CultureInfo.InvariantCulture, out long from) ||
                !long.TryParse(lastMid, NumberStyles.None, CultureInfo.InvariantCulture, out long to))
                return false;
            if (to <= from || to - from >= 100000)
                return false;

            string prefix = first.Substring(0, prefixLen);
            string suffix = first.Substring(firstBodyEnd);
            // 等长场景仅对明确的箱号/份数分母写法（如 1-2、1-9、10-50、1/5）按不补零处理，避免影响常规等长编码。
            if (allowEqualLengthFraction && !FractionSuffix.IsMatch(suffix))
                return false;
            // 变长纯数字范围必须至少带有固定前缀或后缀（如 "-100"、"/100"、"A"），避免把普通两个孤立数字误认作号段
            if (prefix.Length == 0 && suffix.Length == 0)
                return false;

            counter = new PitStopSerialCounter(prefix, suffix, width: 1, from, to, isUnpadded: true);
            return true;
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
            if (string.IsNullOrEmpty(text))
                return text;

            var chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char value = chars[i];
                if (value >= '！' && value <= '～')
                {
                    chars[i] = (char)(value - 0xFEE0);
                }
                else if (value == '　')
                {
                    chars[i] = ' ';
                }
                else if (value >= '\u2F00' && value <= '\u2FD5')
                {
                    // 思源黑体/Noto 等 CJK 字体常将「一/二/寸」等映射为康熙部首码位（如 U+2F00），按同长度归一化以保持切片索引一致。
                    string normalizedChar = value.ToString().Normalize(NormalizationForm.FormKC);
                    if (normalizedChar.Length == 1)
                        chars[i] = normalizedChar[0];
                }
            }
            return new string(chars);
        }
    }
}
