using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WindowsFormsApp3.Services
{
    /// <summary>
    /// 文件名数量提取状态
    /// </summary>
    public enum QuantityExtractionStatus
    {
        /// <summary>未匹配到任何数值</summary>
        NoMatch = 0,

        /// <summary>唯一匹配到一个数值</summary>
        UniqueMatch = 1,

        /// <summary>匹配到多个数值（存在歧义，不自动覆盖）</summary>
        MultipleMatches = 2
    }

    /// <summary>
    /// 单个文件名的数量提取结果
    /// </summary>
    public sealed class QuantityExtractionResult
    {
        public QuantityExtractionStatus Status { get; set; }
        public string Quantity { get; set; }
        public IReadOnlyList<string> MatchedValues { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> MatchedTokens { get; set; } = Array.Empty<string>();
    }

    /// <summary>
    /// 材料选择框批量列表“从文件名提取数量”解析服务
    /// 支持通过逗号分隔配置多个单位，并强制要求仅提取唯一数值。
    /// </summary>
    public static class BatchQuantityExtractionService
    {
        public const string DefaultUnitsSetting = "张";

        private static readonly char[] UnitSeparators = { ',', '，' };

        /// <summary>
        /// 解析以逗号分隔的单位字符串（兼容中英文逗号，自动去空白与忽略大小写去重）
        /// </summary>
        public static List<string> ParseUnits(string rawUnits)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(rawUnits))
            {
                return result;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in rawUnits.Split(UnitSeparators, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = part.Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }

                if (seen.Add(trimmed))
                {
                    result.Add(trimmed);
                }
            }

            return result;
        }

        /// <summary>
        /// 将单位配置规范化为英文逗号分隔的字符串，用于持久化保存与回显
        /// </summary>
        public static string NormalizeUnitsSetting(string rawUnits)
        {
            var units = ParseUnits(rawUnits);
            return units.Count > 0 ? string.Join(",", units) : string.Empty;
        }

        /// <summary>
        /// 获取可直接用于界面显示的持久化单位配置；若为空则回退默认值
        /// </summary>
        public static string ResolveUnitsSettingOrDefault(string savedUnits)
        {
            string normalized = NormalizeUnitsSetting(savedUnits);
            return string.IsNullOrEmpty(normalized) ? DefaultUnitsSetting : normalized;
        }

        /// <summary>
        /// 从单个文件名中按多单位规则提取数量；仅当全局唯一匹配到一个数值时返回 UniqueMatch。
        /// </summary>
        public static QuantityExtractionResult ExtractSingleQuantity(string fileName, IReadOnlyList<string> units)
        {
            if (string.IsNullOrWhiteSpace(fileName) || units == null || units.Count == 0)
            {
                return new QuantityExtractionResult { Status = QuantityExtractionStatus.NoMatch };
            }

            // 按单位长度降序拼接，避免短单位（如 pc）截断长单位（如 pcs）
            var validUnits = units
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(u => u.Length)
                .ToList();

            if (validUnits.Count == 0)
            {
                return new QuantityExtractionResult { Status = QuantityExtractionStatus.NoMatch };
            }

            string unitsPattern = string.Join("|", validUnits.Select(Regex.Escape));
            string pattern = $@"(?<=^|[^\d])(\d+)\s*(?:{unitsPattern})";
            MatchCollection matches = Regex.Matches(fileName, pattern, RegexOptions.IgnoreCase);

            if (matches.Count == 0)
            {
                return new QuantityExtractionResult { Status = QuantityExtractionStatus.NoMatch };
            }

            var values = new List<string>(matches.Count);
            var tokens = new List<string>(matches.Count);
            foreach (Match match in matches)
            {
                values.Add(match.Groups[1].Value);
                tokens.Add(match.Value);
            }

            if (matches.Count == 1)
            {
                return new QuantityExtractionResult
                {
                    Status = QuantityExtractionStatus.UniqueMatch,
                    Quantity = values[0],
                    MatchedValues = values,
                    MatchedTokens = tokens
                };
            }

            return new QuantityExtractionResult
            {
                Status = QuantityExtractionStatus.MultipleMatches,
                Quantity = null,
                MatchedValues = values,
                MatchedTokens = tokens
            };
        }

        private static readonly Regex LayoutPlateCountRegex = new Regex(@"(\d+)\s*版", RegexOptions.Compiled);
        private static readonly Regex LayoutGridRegex = new Regex(@"(\d+)\s*[×xX*]\s*(\d+)", RegexOptions.Compiled);

        /// <summary>
        /// 从 LayoutInfo（如 "4×5 · 20版"、"20"、"4×5"）中解析单版布局数。
        /// 未计算（"-" 或空）或非正数时返回 false。
        /// </summary>
        public static bool TryParseLayoutCount(string layoutInfo, out int layoutCount)
        {
            layoutCount = 0;
            if (string.IsNullOrWhiteSpace(layoutInfo))
            {
                return false;
            }

            string trimmed = layoutInfo.Trim();
            if (trimmed == "-")
            {
                return false;
            }

            // 1. 优先匹配“· 20版”格式
            Match plateMatch = LayoutPlateCountRegex.Match(trimmed);
            if (plateMatch.Success && int.TryParse(plateMatch.Groups[1].Value, out int parsedPlate) && parsedPlate > 0)
            {
                layoutCount = parsedPlate;
                return true;
            }

            // 2. 兼容纯数字格式
            if (int.TryParse(trimmed, out int directCount) && directCount > 0)
            {
                layoutCount = directCount;
                return true;
            }

            // 3. 兼容“行×列”格式
            Match gridMatch = LayoutGridRegex.Match(trimmed);
            if (gridMatch.Success
                && int.TryParse(gridMatch.Groups[1].Value, out int rows)
                && int.TryParse(gridMatch.Groups[2].Value, out int cols)
                && rows > 0 && cols > 0)
            {
                long product = (long)rows * cols;
                if (product > 0 && product <= int.MaxValue)
                {
                    layoutCount = (int)product;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 按版数计算增减后的新数量（实际增减个数 = 增减版数 × 布局数，结果不低于 1）。
        /// </summary>
        public static bool TryAdjustQuantityByPlates(string currentQuantityText, string layoutInfo, int plateDelta, out int newQuantity, out int actualItemDelta)
        {
            newQuantity = 0;
            actualItemDelta = 0;
            if (!TryParseLayoutCount(layoutInfo, out int layoutCount))
            {
                return false;
            }

            int.TryParse(currentQuantityText, out int currentQty);
            long deltaLong = (long)plateDelta * layoutCount;
            long computed = currentQty + deltaLong;
            if (computed < 1)
            {
                computed = 1;
            }
            else if (computed > int.MaxValue)
            {
                computed = int.MaxValue;
            }

            actualItemDelta = deltaLong > int.MaxValue ? int.MaxValue : (deltaLong < int.MinValue ? int.MinValue : (int)deltaLong);
            newQuantity = (int)computed;
            return true;
        }

        /// <summary>
        /// 计算单文件模式下应叠加到每个数量上的实际个数增量（按个数直接返回原值，按版数返回 版数×布局数）。
        /// </summary>
        public static bool TryResolveSingleFileIncrementDelta(
            int inputIncrement,
            bool byPlates,
            bool isImpositionEnabled,
            int layoutCount,
            out int actualItemDelta)
        {
            actualItemDelta = 0;
            if (!byPlates)
            {
                actualItemDelta = inputIncrement;
                return true;
            }

            if (inputIncrement == 0)
            {
                actualItemDelta = 0;
                return true;
            }

            if (!isImpositionEnabled || layoutCount <= 0)
            {
                return false;
            }

            long product = (long)inputIncrement * layoutCount;
            actualItemDelta = product > int.MaxValue
                ? int.MaxValue
                : (product < int.MinValue ? int.MinValue : (int)product);
            return true;
        }

        /// <summary>
        /// 生成单文件模式数量增量输入框的悬停换算提示语。
        /// </summary>
        public static string BuildSingleFileIncrementToolTip(
            string quantityText,
            string incrementText,
            bool byPlates,
            bool isImpositionEnabled,
            int layoutCount)
        {
            string trimmedInc = (incrementText ?? string.Empty).Trim();
            bool hasInc = int.TryParse(trimmedInc, out int incVal);

            if (!byPlates)
            {
                if (hasInc && incVal != 0)
                {
                    string sign = incVal > 0 ? "+" : string.Empty;
                    string preview = BuildQuantityPreviewSuffix(quantityText, incVal);
                    return $"按个数增量：{sign}{incVal}个{preview}\n点击右侧「个」可切换为按版数增量";
                }
                return "按个数增量：输入增量值，确认后自动加到每个数量上\n点击右侧「个」可切换为按版数增量";
            }

            if (!isImpositionEnabled || layoutCount <= 0)
            {
                return "按版数增量：当前未启用拼版或暂无有效布局数，无法按版换算\n请先开启智能拼版，或点击右侧「版」切回按个数";
            }

            if (hasInc && incVal != 0)
            {
                long actualDeltaLong = (long)incVal * layoutCount;
                int actualDelta = actualDeltaLong > int.MaxValue ? int.MaxValue : (int)actualDeltaLong;
                string incSign = incVal > 0 ? "+" : string.Empty;
                string actSign = actualDelta > 0 ? "+" : string.Empty;
                string preview = BuildQuantityPreviewSuffix(quantityText, actualDelta);
                return $"按版数增量：{incSign}{incVal}版 × {layoutCount} = {actSign}{actualDelta}个{preview}\n点击右侧「版」可切回按个数增量";
            }

            return $"按版数增量：当前布局数 {layoutCount}（输入版数将按 版数 × {layoutCount} 换算）\n点击右侧「版」可切回按个数增量";
        }

        private static string BuildQuantityPreviewSuffix(string quantityText, int actualDelta)
        {
            if (string.IsNullOrWhiteSpace(quantityText))
            {
                return string.Empty;
            }

            var parts = quantityText.Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .ToList();
            if (parts.Count == 0 || parts.Any(p => !int.TryParse(p, out _)))
            {
                return string.Empty;
            }

            var finals = parts.Select(p => Math.Max(1, int.Parse(p) + actualDelta).ToString());
            return $"（最终：{string.Join(",", finals)}）";
        }
    }
}
