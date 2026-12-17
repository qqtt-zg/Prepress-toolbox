using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Services
{
    internal sealed class PitStopSerialBoundsCheckResult
    {
        public string ExpectedFirstCode { get; set; }
        public string ExpectedLastCode { get; set; }
        public int CheckedLastPageNumber { get; set; }
        /// <summary>true=首尾码一致，false=不符或无法确认（如已转曲），null=不适用/未核对</summary>
        public bool? Matches { get; set; }
        public string Badge { get; set; }
        public string Detail { get; set; }
        public bool FirstPageFoundFirst { get; set; }
        public bool LastPageFoundLast { get; set; }
        public bool FirstPageContainsLast { get; set; }
        public bool LastPageContainsFirst { get; set; }
        /// <summary>第 1 页仅检出裸流水号但丢失前缀（如 S/N:）。</summary>
        public bool FirstPageMissingPrefix { get; set; }
        /// <summary>末页仅检出裸流水号但丢失前缀（如 S/N:）。</summary>
        public bool LastPageMissingPrefix { get; set; }
        /// <summary>是否已抽检第 2 页以区分「仅未按一式多份」与「已按一式多份但少码」。</summary>
        public bool CheckedSecondPage { get; set; }
        /// <summary>第 2 页是否同样包含预期首码（true 表示同号连出，已按一式多份生成）。</summary>
        public bool SecondPageContainsFirst { get; set; }
        public bool IsLikelyOutlined { get; set; }
        public bool UsedPopplerFallback { get; set; }
        public IReadOnlyList<string> FirstPageTextSample { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> LastPageTextSample { get; set; } = Array.Empty<string>();
    }

    /// <summary>
    /// 静默核对已保存 PDF 第 1 页首码与末页尾码是否与预期流水号一致。
    /// </summary>
    internal static class PitStopSavedPdfVerifyService
    {
        private const int MaxSampleLines = 40;
        private static readonly Regex LeadingSerialPrefix = new Regex(
            @"^(?<prefix>(?:SERIAL(?:[ \t]+(?:NO\.?|NUMBER))?|(?<!\.)S[/.]N\.?|(?<![A-Z0-9_])SN\.?(?=[ \t]*:))[ \t]*:?[ \t]*)(?<code>.+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>
        /// 单次打开 PDF 完成总页数、成品尺寸框与首/第2/末页流水号联核，避免反复打开文件。
        /// </summary>
        internal static async Task<(int TotalPages, PitStopFinishedPageSize PageSize, PitStopSerialBoundsCheckResult SerialBounds)>
            InspectSavedDocumentAsync(
                string path,
                int boxPageNumber,
                bool verifySerialBounds,
                string expectedFirstCode,
                string expectedLastCode,
                bool checkSecondPage = false,
                CancellationToken token = default)
        {
            string expectedFirst = expectedFirstCode?.Trim();
            string expectedLast = expectedLastCode?.Trim();
            bool needSerial = verifySerialBounds &&
                (!string.IsNullOrEmpty(expectedFirst) || !string.IsNullOrEmpty(expectedLast));

            var snapshot = PdfRegionTextExtractor.ReadDocumentSnapshot(
                path,
                boxPageNumber,
                readFirstPage: needSerial,
                readSecondPage: needSerial && checkSecondPage && !string.IsNullOrEmpty(expectedFirst),
                readLastPage: needSerial,
                cancellationToken: token);

            if (!verifySerialBounds)
                return (snapshot.TotalPages, snapshot.PageSize, null);

            if (string.IsNullOrEmpty(expectedFirst) && string.IsNullOrEmpty(expectedLast))
            {
                return (snapshot.TotalPages, snapshot.PageSize, new PitStopSerialBoundsCheckResult
                {
                    Matches = null,
                    Badge = "未设首尾码",
                    Detail = "原稿未识别出明确的首尾流水号，跳过首尾码核对。"
                });
            }

            if (snapshot.TotalPages <= 0)
            {
                return (snapshot.TotalPages, snapshot.PageSize, new PitStopSerialBoundsCheckResult
                {
                    ExpectedFirstCode = expectedFirst,
                    ExpectedLastCode = expectedLast,
                    Matches = false,
                    Badge = "首尾不符",
                    Detail = "已保存 PDF 无有效页面，无法核对首尾流水号。"
                });
            }

            var serialResult = await EvaluateExtractedPagesAsync(
                path, snapshot.TotalPages, snapshot.Pages, expectedFirst, expectedLast, checkSecondPage, token)
                .ConfigureAwait(false);
            return (snapshot.TotalPages, snapshot.PageSize, serialResult);
        }

        internal static async Task<PitStopSerialBoundsCheckResult> VerifySerialBoundsAsync(
            string path, int totalPages, string expectedFirstCode, string expectedLastCode,
            CancellationToken token = default, bool checkSecondPage = false)
        {
            string expectedFirst = expectedFirstCode?.Trim();
            string expectedLast = expectedLastCode?.Trim();
            if (string.IsNullOrEmpty(expectedFirst) && string.IsNullOrEmpty(expectedLast))
            {
                return new PitStopSerialBoundsCheckResult
                {
                    Matches = null,
                    Badge = "未设首尾码",
                    Detail = "原稿未识别出明确的首尾流水号，跳过首尾码核对。"
                };
            }

            if (totalPages <= 0)
            {
                return new PitStopSerialBoundsCheckResult
                {
                    ExpectedFirstCode = expectedFirst,
                    ExpectedLastCode = expectedLast,
                    Matches = false,
                    Badge = "首尾不符",
                    Detail = "已保存 PDF 无有效页面，无法核对首尾流水号。"
                };
            }

            var snapshot = PdfRegionTextExtractor.ReadDocumentSnapshot(
                path,
                boxPageNumber: 0,
                readFirstPage: true,
                readSecondPage: checkSecondPage && !string.IsNullOrEmpty(expectedFirst),
                readLastPage: true,
                cancellationToken: token);

            return await EvaluateExtractedPagesAsync(
                path, snapshot.TotalPages, snapshot.Pages, expectedFirst, expectedLast, checkSecondPage, token)
                .ConfigureAwait(false);
        }

        private static async Task<PitStopSerialBoundsCheckResult> EvaluateExtractedPagesAsync(
            string path,
            int totalPages,
            Dictionary<int, PitStopPdfPageText> extractedPages,
            string expectedFirst,
            string expectedLast,
            bool checkSecondPage,
            CancellationToken token)
        {
            var firstPage = extractedPages[1];
            firstPage = await PitStopPopplerTextReader.RecoverAsync(path, firstPage, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            PitStopPdfPageText lastPage = firstPage;
            if (totalPages > 1)
            {
                lastPage = extractedPages[totalPages];
                lastPage = await PitStopPopplerTextReader.RecoverAsync(path, lastPage, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
            }

            PitStopPdfPageText secondPage = null;
            if (checkSecondPage && totalPages >= 2 && !string.IsNullOrEmpty(expectedFirst))
            {
                if (totalPages == 2)
                {
                    secondPage = lastPage;
                }
                else
                {
                    secondPage = extractedPages[2];
                    secondPage = await PitStopPopplerTextReader.RecoverAsync(path, secondPage, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                }
            }

            var firstLines = firstPage.Lines.Select(line => line.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
            var lastLines = lastPage.Lines.Select(line => line.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
            IReadOnlyList<string> secondLines = secondPage != null
                ? secondPage.Lines.Select(line => line.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray()
                : null;

            return EvaluatePages(
                firstLines, lastLines, totalPages, expectedFirst, expectedLast,
                usedPopplerFallback: firstPage.IsPopplerFallback || lastPage.IsPopplerFallback || (secondPage?.IsPopplerFallback ?? false),
                secondPageLines: secondLines);
        }

        internal static PitStopSerialBoundsCheckResult EvaluatePages(
            IReadOnlyList<string> firstPageLines, IReadOnlyList<string> lastPageLines,
            int totalPages, string expectedFirstCode, string expectedLastCode, bool usedPopplerFallback = false,
            IReadOnlyList<string> secondPageLines = null)
        {
            string expectedFirst = expectedFirstCode?.Trim();
            string expectedLast = expectedLastCode?.Trim();
            var firstSample = (firstPageLines ?? Array.Empty<string>()).Take(MaxSampleLines).ToArray();
            var lastSample = (lastPageLines ?? Array.Empty<string>()).Take(MaxSampleLines).ToArray();

            var result = new PitStopSerialBoundsCheckResult
            {
                ExpectedFirstCode = expectedFirst,
                ExpectedLastCode = expectedLast,
                CheckedLastPageNumber = totalPages,
                UsedPopplerFallback = usedPopplerFallback,
                FirstPageTextSample = firstSample,
                LastPageTextSample = lastSample
            };

            if (string.IsNullOrEmpty(expectedFirst) && string.IsNullOrEmpty(expectedLast))
            {
                result.Matches = null;
                result.Badge = "未设首尾码";
                result.Detail = "原稿未识别出明确的首尾流水号，跳过首尾码核对。";
                return result;
            }

            bool noFirstText = firstSample.Length == 0;
            bool noLastText = lastSample.Length == 0;
            if (noFirstText && noLastText)
            {
                result.IsLikelyOutlined = true;
                result.Matches = false;
                result.Badge = "未读到文字";
                result.Detail = $"第 1 页与第 {totalPages} 页均未读到可识别文字（动作可能已将文字转曲），请人工核对首码 {expectedFirst ?? "—"} / 尾码 {expectedLast ?? "—"}。";
                return result;
            }

            bool checkFirst = !string.IsNullOrEmpty(expectedFirst);
            bool checkLast = !string.IsNullOrEmpty(expectedLast);
            bool distinctBounds = checkFirst && checkLast &&
                !string.Equals(expectedFirst, expectedLast, StringComparison.OrdinalIgnoreCase);

            result.FirstPageFoundFirst = !checkFirst || ContainsSerialCode(firstPageLines, expectedFirst);
            result.LastPageFoundLast = !checkLast || ContainsSerialCode(lastPageLines, expectedLast);

            if (secondPageLines != null && totalPages >= 2 && checkFirst && secondPageLines.Count > 0)
            {
                result.CheckedSecondPage = true;
                result.SecondPageContainsFirst = ContainsSerialCode(secondPageLines, expectedFirst);
            }

            // 多页且首尾码不同时：第 1 页不应同时出现尾码，末页也不应同时出现首码（防漏删原稿说明区或错码）。
            if (distinctBounds && totalPages > 1)
            {
                result.FirstPageContainsLast = ContainsSerialCode(firstPageLines, expectedLast);
                result.LastPageContainsFirst = ContainsSerialCode(lastPageLines, expectedFirst);
            }

            // 裸码缺失前缀诊断：成品正文原本印有前缀（如 S/N:）但替换动作删掉了前缀，只留裸流水号。
            string firstPrefix = null;
            string bareFirst = null;
            string lastPrefix = null;
            string bareLast = null;
            bool hasFirstPrefix = checkFirst && TrySplitSerialPrefix(expectedFirst, out firstPrefix, out bareFirst);
            bool hasLastPrefix = checkLast && TrySplitSerialPrefix(expectedLast, out lastPrefix, out bareLast);
            string firstAntiCode = hasLastPrefix ? bareLast : expectedLast;
            string lastAntiCode = hasFirstPrefix ? bareFirst : expectedFirst;

            if (!result.FirstPageFoundFirst && !noFirstText && hasFirstPrefix && ContainsSerialCode(firstPageLines, bareFirst))
            {
                bool mixedWithLast = distinctBounds && totalPages > 1 && ContainsSerialCode(firstPageLines, firstAntiCode);
                if (!mixedWithLast)
                    result.FirstPageMissingPrefix = true;
            }
            if (!result.LastPageFoundLast && !noLastText && hasLastPrefix && ContainsSerialCode(lastPageLines, bareLast))
            {
                bool mixedWithFirst = distinctBounds && totalPages > 1 && ContainsSerialCode(lastPageLines, lastAntiCode);
                if (!mixedWithFirst)
                    result.LastPageMissingPrefix = true;
            }

            bool firstOk = result.FirstPageFoundFirst && !result.FirstPageContainsLast;
            bool lastOk = result.LastPageFoundLast && !result.LastPageContainsFirst;

            if (firstOk && lastOk)
            {
                result.Matches = true;
                result.Badge = "首尾一致";
                result.Detail = totalPages > 1
                    ? $"第 1 页首码 {expectedFirst} 一致 · 第 {totalPages} 页尾码 {expectedLast} 一致"
                    : $"第 1 页流水号 {expectedFirst ?? expectedLast} 一致";
                return result;
            }

            result.Matches = false;
            var details = new List<string>();
            if (!result.FirstPageFoundFirst)
            {
                if (result.FirstPageMissingPrefix)
                    details.Add($"第 1 页仅检出裸码 {bareFirst}，缺少前缀 {firstPrefix}（预期 {expectedFirst}）");
                else
                    details.Add(noFirstText
                        ? $"第 1 页未读到文字层（可能已转曲），无法确认首码 {expectedFirst}"
                        : $"第 1 页未检出预期首码 {expectedFirst}");
            }
            else if (result.FirstPageContainsLast)
                details.Add($"第 1 页同时出现首码 {expectedFirst} 与尾码 {expectedLast}（疑似残留原稿说明区或起止号异常）");
            else if (checkFirst)
                details.Add($"第 1 页首码 {expectedFirst} 一致");

            if (!result.LastPageFoundLast)
            {
                if (result.LastPageMissingPrefix)
                    details.Add($"第 {totalPages} 页仅检出裸码 {bareLast}，缺少前缀 {lastPrefix}（预期 {expectedLast}）");
                else
                    details.Add(noLastText
                        ? $"第 {totalPages} 页未读到文字层（可能已转曲），无法确认尾码 {expectedLast}"
                        : $"第 {totalPages} 页未检出预期尾码 {expectedLast}");
            }
            else if (result.LastPageContainsFirst)
                details.Add($"第 {totalPages} 页同时出现尾码 {expectedLast} 与首码 {expectedFirst}（疑似残留原稿说明区或起止号异常）");
            else if (checkLast)
                details.Add($"第 {totalPages} 页尾码 {expectedLast} 一致");

            bool onlyMissingPrefix = (firstOk || result.FirstPageMissingPrefix) &&
                                     (lastOk || result.LastPageMissingPrefix) &&
                                     (result.FirstPageMissingPrefix || result.LastPageMissingPrefix);
            result.Badge = onlyMissingPrefix ? "缺少前缀"
                : (!firstOk && !lastOk) ? "首尾不符"
                : !firstOk ? "首码不符"
                : "尾码不符";
            result.Detail = string.Join("\n", details);
            return result;
        }

        internal static bool TrySplitSerialPrefix(string expected, out string prefix, out string bareCode)
        {
            prefix = null;
            bareCode = null;
            if (string.IsNullOrWhiteSpace(expected))
                return false;

            string normalized = NormalizeForMatch(expected);
            Match match = LeadingSerialPrefix.Match(normalized);
            if (!match.Success)
                return false;

            string matchedPrefix = match.Groups["prefix"].Value.Trim();
            string matchedCode = match.Groups["code"].Value.Trim();
            if (matchedPrefix.Length == 0 || matchedCode.Length == 0)
                return false;

            prefix = matchedPrefix;
            bareCode = matchedCode;
            return true;
        }

        internal static bool ContainsSerialCode(IReadOnlyList<string> pageLines, string expectedCode)
        {
            if (pageLines == null || pageLines.Count == 0 || string.IsNullOrWhiteSpace(expectedCode))
                return false;

            string normalizedExpected = NormalizeForMatch(expectedCode);
            if (normalizedExpected.Length == 0)
                return false;

            // 允许前缀标签与号码之间在 PDF 提取后存在多余或缺失的空白（如 "S/N: AA0001" vs "S/N:AA0001"）。
            string compactExpected = RemoveWhitespace(normalizedExpected);
            string pattern = BuildBoundaryPattern(normalizedExpected);
            string compactPattern = BuildBoundaryPattern(compactExpected);

            foreach (string rawLine in pageLines)
            {
                if (string.IsNullOrWhiteSpace(rawLine))
                    continue;
                string line = NormalizeForMatch(rawLine);
                if (Regex.IsMatch(line, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150)))
                    return true;
                if (compactExpected != normalizedExpected || line.IndexOf(' ') >= 0)
                {
                    string compactLine = RemoveWhitespace(line);
                    if (Regex.IsMatch(compactLine, compactPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150)))
                        return true;
                }
            }

            // 若标签和号码在 PDF 中被拆成相邻两行（例如上一行 "S/N:"、下一行 "AA0001"），拼接后再查一次。
            if (pageLines.Count > 1)
            {
                string joined = NormalizeForMatch(string.Join(" ", pageLines));
                if (Regex.IsMatch(joined, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)))
                    return true;
                string compactJoined = RemoveWhitespace(joined);
                if (Regex.IsMatch(compactJoined, compactPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)))
                    return true;
            }

            return false;
        }

        private static string BuildBoundaryPattern(string value)
        {
            string escaped = Regex.Escape(value);
            bool startsWithAlphaNum = IsAsciiAlphaNum(value[0]);
            bool endsWithAlphaNum = IsAsciiAlphaNum(value[value.Length - 1]);
            string leftBoundary = startsWithAlphaNum ? "(?<![A-Z0-9])" : "";
            string rightBoundary = endsWithAlphaNum ? "(?![A-Z0-9])" : "";
            return leftBoundary + escaped + rightBoundary;
        }

        private static bool IsAsciiAlphaNum(char c) =>
            (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        private static string NormalizeForMatch(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";
            var sb = new StringBuilder(value.Length);
            bool previousSpace = false;
            foreach (char ch in value)
            {
                char mapped = ch switch
                {
                    '\u3000' => ' ',
                    '：' => ':',
                    '－' or '—' or '–' => '-',
                    '／' => '/',
                    >= '０' and <= '９' => (char)(ch - '０' + '0'),
                    >= 'Ａ' and <= 'Ｚ' => (char)(ch - 'Ａ' + 'A'),
                    >= 'ａ' and <= 'ｚ' => (char)(ch - 'ａ' + 'a'),
                    _ => ch
                };
                if (char.IsWhiteSpace(mapped))
                {
                    if (!previousSpace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        previousSpace = true;
                    }
                }
                else
                {
                    sb.Append(mapped);
                    previousSpace = false;
                }
            }
            return sb.ToString().Trim();
        }

        private static string RemoveWhitespace(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";
            var sb = new StringBuilder(value.Length);
            foreach (char ch in value)
            {
                if (!char.IsWhiteSpace(ch))
                    sb.Append(ch);
            }
            return sb.ToString();
        }
    }
}
