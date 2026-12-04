using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Services
{
    public static class PitStopSerialParserService
    {
        private const string Code = @"[A-Z0-9]+(?:-[A-Z0-9]+)*";
        private const string PoLabel = @"(?<![A-Z0-9_])PO[ \t]*(?:NO\.?(?![A-Z_])[ \t]*[:.]?|#[:]?|号[ \t]*:?|:)";
        private const string OtherField = @"(?:MODEL[ \t]+(?:NO\.?|NUMBER)|型号|尺寸|日期|数量|[A-Z][A-Z \t]{0,30})[ \t]*:";
        private const string SerialLabel = @"(?:(?:编辑内容|更改内容|修改内容)[ \t]*:[ \t]*)?(?:流水号(?:范围|由)?|序列号(?:范围|由)?|起始码|SERIAL(?:[ \t]+(?:NO\.?|NUMBER))?|S/N\.?)[ \t]*:?";
        private const string InlineSerialPrefix = @"(?:SERIAL(?:[ \t]+(?:NO\.?|NUMBER))?|S/N\.?)[ \t]*:?[ \t]*";
        private static readonly Regex Po = Pattern(PoLabel);
        private static readonly Regex NextField = Pattern(PoLabel + "|" + OtherField);
        private static readonly Regex PoValue = Pattern(@"^[A-Z0-9][A-Z0-9 /-]{1,23}[A-Z0-9]$");
        private static readonly Regex Interference = Pattern("^(?:" + PoLabel + "|" + OtherField + ")");
        private static readonly Regex Serial = Pattern("^" + SerialLabel);
        private static readonly Regex PrefixedRange = Pattern(@"(?<![A-Z0-9_/-])" + InlineSerialPrefix + @"(" + Code + @")[ \t]*(?:到|至|~|—|-)[ \t]*" + InlineSerialPrefix + @"(" + Code + @")(?![A-Z0-9_/-])");
        private static readonly Regex ExplicitRange = Pattern(@"(?<![A-Z0-9_/-])(" + Code + @")[ \t]*(?:到|至|~|—)[ \t]*(" + Code + @")(?![A-Z0-9_/-])");
        private static readonly Regex DashedRange = Pattern(@"(?<![A-Z0-9_/-])" + Code + @"(?:[ \t]*-[ \t]+" + Code + @"|[ \t]+-[ \t]*" + Code + @")?(?![A-Z0-9_/-])");
        private static readonly Regex MeasurementUnitAfter = Pattern(@"^[ \t]*(?:V~?|VAC|VDC|HZ|W|KW|A|MA|MM|CM|KG|G|L|ML|℃|°C|°F)\b");
        private static readonly Regex SingleCode = Pattern("^" + Code + "$");
        private static readonly Regex Date = Pattern(@"^[0-9]{4}-[0-9]{1,2}-[0-9]{1,2}$");
        private static readonly Regex Copies = Pattern(@"一式[ \t]*(?:两|二|2)[ \t]*份");

        public static PitStopSerialExtractResult ParseSerial(string text, int tailWidth = 4,
            bool smartDiff = false, int? orderQuantity = null)
        {
            if (tailWidth < 3 || tailWidth > 6)
                throw new ArgumentOutOfRangeException(nameof(tailWidth));

            string normalized = NormalizeWidth(text ?? "");
            var ranges = new HashSet<(string First, string Last)>();
            var singles = new HashSet<string>(StringComparer.Ordinal);
            foreach (string input in Lines(normalized))
            {
                string line = input.Trim();
                bool labeled = Serial.IsMatch(line);
                if (labeled)
                    line = Serial.Replace(line, "", 1).Trim();
                else if (Interference.IsMatch(line))
                    continue;

                var prefixedMatches = PrefixedRange.Matches(line);
                if (prefixedMatches.Count > 0)
                {
                    bool addedPrefixed = false;
                    foreach (Match match in prefixedMatches)
                    {
                        string first = match.Groups[1].Value;
                        string last = match.Groups[2].Value;
                        if (SameShape(first, last))
                        {
                            AddRange(first, last, ranges);
                            addedPrefixed = true;
                        }
                    }
                    if (addedPrefixed)
                        continue;
                }

                var matches = ExplicitRange.Matches(line);
                if (matches.Count > 0)
                {
                    foreach (Match match in matches)
                        AddRange(match.Groups[1].Value, match.Groups[2].Value, ranges);
                    continue;
                }

                foreach (Match match in DashedRange.Matches(line))
                {
                    string value = match.Value;
                    if (value.Length > 257 || Date.IsMatch(value))
                        continue;
                    // 排除铭牌中的电气/物理参数范围（如 "220-240 V~"、"50-60 Hz"）。
                    string trailing = line.Substring(match.Index + match.Length);
                    if (MeasurementUnitAfter.IsMatch(trailing))
                        continue;
                    for (int index = value.IndexOf('-'); index >= 0; index = value.IndexOf('-', index + 1))
                    {
                        string first = value.Substring(0, index).TrimEnd();
                        string last = value.Substring(index + 1).TrimStart();
                        if (SameShape(first, last))
                            AddRange(first, last, ranges);
                    }
                }

                if (labeled && IsCode(line))
                    singles.Add(line);
            }

            var result = new PitStopSerialExtractResult
            {
                CopiesPerNumber = Copies.IsMatch(normalized) ? 2 : 1,
                Candidates = Array.Empty<PitStopSerialCounter>(),
                Suggestions = Array.Empty<PitStopSerialCounter>()
            };
            if (ranges.Count != 1)
            {
                if (ranges.Count == 0 && singles.Count == 1)
                    result.FirstCode = singles.Single();
                result.Warning = ranges.Count > 1 ? "找到多个流水号范围，请确认原稿。" : "未确认完整流水号范围。";
                return result;
            }

            (string firstCode, string lastCode) = ranges.Single();
            result.FirstCode = firstCode;
            result.LastCode = lastCode;
            var candidates = FindCounters(firstCode, lastCode);
            result.Candidates = candidates;
            result.Suggestions = orderQuantity.HasValue
                ? candidates.Where(item => item.Count == orderQuantity.Value).ToArray()
                : candidates;

            if (smartDiff && candidates.Count > 0)
            {
                bool sameSequence = candidates.All(item =>
                    string.Equals(item.Suffix, candidates[0].Suffix, StringComparison.Ordinal) &&
                    item.Count == candidates[0].Count);
                if (sameSequence && (!orderQuantity.HasValue || candidates[0].Count == orderQuantity.Value))
                {
                    result.Selected = candidates.FirstOrDefault(item => item.Width == tailWidth)
                        ?? candidates[candidates.Count - 1];
                }
            }
            if (!smartDiff)
            {
                // 允许固定非数字结尾后缀（如 "...3243V1" 里的 "V1"），后缀不以数字开头时右边界唯一无歧义。
                result.Selected = candidates.SingleOrDefault(item =>
                    item.Width == tailWidth && IsFixedNonDigitSuffix(item.Suffix));
                if (firstCode == lastCode && firstCode.Length >= tailWidth &&
                    (!orderQuantity.HasValue || orderQuantity.Value == 1))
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
                var qtyMatches = candidates.Where(item =>
                    item.Count == orderQuantity.Value ||
                    (result.CopiesPerNumber > 1 && item.Count * result.CopiesPerNumber == orderQuantity.Value)).ToList();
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
                result.Warning = orderQuantity.HasValue && result.Suggestions.Count == 0
                    ? "号段计算结果与订单数量不一致，请复核。"
                    : candidates.Count == 0
                        ? "首尾码不构成固定宽度的递增号段，请核对进位、顺序或固定字符。"
                        : "请确认实际变化位后复制。";
            }
            return result;
        }

        public static PitStopPoResult ComparePo(string body, string instructions, bool regionsVerified)
        {
            var left = ReadPo(body);
            var right = ReadPo(instructions);
            var result = new PitStopPoResult
            {
                BodyValues = left.Values,
                InstructionValues = right.Values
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

        public static bool CanAutoCopy(bool enabled, bool sourceVerified, bool pageMappingConfirmed,
            bool actionVerified, bool serialConfirmed) =>
            enabled && sourceVerified && pageMappingConfirmed && actionVerified && serialConfirmed;

        private static readonly Regex CodeToken = Pattern(@"(?<![A-Z0-9_/-])(" + Code + @")(?![A-Z0-9_/-])");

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

            bool hasSplit = hasExplicitBody || anchorTop > 0.15f;
            List<PitStopPdfTextLine> productLines;
            if (hasExplicitBody)
            {
                productLines = lines.Where(line =>
                    bodyRegion.Contains(line.Bounds) &&
                    (instructionRegion.IsEmpty || !instructionRegion.Contains(line.Bounds))).ToList();
            }
            else if (anchorTop > 0.15f)
            {
                productLines = lines.Where(line => line.Bounds.Bottom <= anchorTop + 0.01f).ToList();
            }
            else
            {
                productLines = lines.ToList();
            }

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
            PitStopPdfTextSpan fallback = null;
            foreach (var span in spans)
            {
                if (string.IsNullOrWhiteSpace(span.Text))
                    continue;
                string spanNorm = NormalizeWidth(span.Text).ToUpperInvariant();
                if (spanNorm.Contains(tokenUpper))
                    return span;

                // 若流水号跨越多个 Span（例如固定前缀与末尾数字分属不同 Span），优先取包含尾部数字的 Span
                string tailDigits = new string(tokenUpper.Reverse().TakeWhile(IsDigit).Reverse().ToArray());
                if (tailDigits.Length >= 2 && spanNorm.Contains(tailDigits))
                    fallback = span;
                else if (fallback == null && spanNorm.Any(IsDigit))
                    fallback = span;
            }
            return fallback ?? spans.LastOrDefault(s => !string.IsNullOrWhiteSpace(s.FontName) || s.FontSizePt.HasValue);
        }

        private static (IReadOnlyList<string> Values, bool Ambiguous) ReadPo(string text)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool malformed = false;
            string[] lines = Lines(text ?? "");
            for (int index = 0; index < lines.Length; index++)
            {
                string line = NormalizeWidth(lines[index]);
                foreach (Match label in Po.Matches(line))
                {
                    int start = label.Index + label.Length;
                    var field = NextField.Match(line, start);
                    int end = field.Success ? field.Index : line.Length;
                    string actual = lines[index].Substring(start, end - start).Trim();
                    if (!field.Success && actual.Length == 0 && index + 1 < lines.Length &&
                        !NextField.IsMatch(NormalizeWidth(lines[index + 1])))
                        actual = lines[index + 1].Trim();

                    string canonical = NormalizeWidth(actual);
                    if (!PoValue.IsMatch(canonical))
                        malformed = true;
                    if (actual.Length > 0 && !values.ContainsKey(canonical.ToUpperInvariant()))
                        values.Add(canonical.ToUpperInvariant(), actual);
                }
            }
            return (values.Values.ToArray(), malformed || values.Count > 1);
        }

        private static void AddRange(string first, string last, HashSet<(string First, string Last)> ranges)
        {
            if (IsCode(first) && IsCode(last) && !Date.IsMatch(first) && !Date.IsMatch(last))
                ranges.Add((first, last));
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
