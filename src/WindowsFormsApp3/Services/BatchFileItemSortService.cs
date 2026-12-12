using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Services
{
    /// <summary>
    /// 左侧待处理文件排序服务；未匹配项始终排在匹配项之前。
    /// </summary>
    public static class BatchFileItemSortService
    {
        private static readonly IComparer<string> ExplorerFileNameComparer =
            Comparer<string>.Create(PdfSplitService.CompareExplorerFileName);

        private static readonly IComparer<string> SerialNumberComparer =
            Comparer<string>.Create(CompareSerialNumber);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int StrCmpLogicalW(string psz1, string psz2);

        /// <summary>
        /// 序号自然排序：忽略首尾空白，按自然数字顺序比较（1 &lt; 2 &lt; 10，01 &lt; 02 &lt; 10，A-2 &lt; A-10）
        /// </summary>
        public static int CompareSerialNumber(string serialA, string serialB)
        {
            string a = (serialA ?? string.Empty).Trim();
            string b = (serialB ?? string.Empty).Trim();
            if (string.Equals(a, b, StringComparison.Ordinal))
                return 0;

            int cmp = StrCmpLogicalW(a, b);
            if (cmp != 0)
                return Math.Sign(cmp);

            return Math.Sign(StringComparer.OrdinalIgnoreCase.Compare(a, b));
        }

        public static List<BatchFileItem> Sort(
            IEnumerable<BatchFileItem> items,
            string propertyName,
            bool ascending)
        {
            var source = (items ?? Enumerable.Empty<BatchFileItem>())
                .Where(item => item != null)
                .OrderBy(item => item.IsExcelMatched ? 1 : 0);

            IOrderedEnumerable<BatchFileItem> sorted = propertyName switch
            {
                nameof(BatchFileItem.SerialNumber) => OrderSerialNumber(source, ascending),
                nameof(BatchFileItem.FileName) => OrderExplorerFileName(source, ascending),
                nameof(BatchFileItem.OrderNumber) => OrderText(source, item => item.OrderNumber, ascending),
                nameof(BatchFileItem.Quantity) => OrderNumber(source, item => ParseLong(item.Quantity), ascending),
                nameof(BatchFileItem.PageCount) => OrderNumber(source, item => item.PageCount ?? int.MinValue, ascending),
                nameof(BatchFileItem.Dimensions) => OrderNumber(source, item => ParseDimensionArea(item.Dimensions), ascending),
                nameof(BatchFileItem.LayoutInfo) => OrderText(source, item => item.LayoutInfo, ascending),
                _ => OrderNumber(source, item => item.Index, ascending)
            };

            return sorted.ThenBy(item => item.FileName, ExplorerFileNameComparer).ToList();
        }

        private static IOrderedEnumerable<BatchFileItem> OrderSerialNumber(
            IOrderedEnumerable<BatchFileItem> source,
            bool ascending)
        {
            // 空白序号统一排在末尾，不随升降序浮到顶部
            var grouped = source.ThenBy(item => string.IsNullOrWhiteSpace(item.SerialNumber) ? 1 : 0);
            return ascending
                ? grouped.ThenBy(item => item.SerialNumber, SerialNumberComparer)
                : grouped.ThenByDescending(item => item.SerialNumber, SerialNumberComparer);
        }

        private static IOrderedEnumerable<BatchFileItem> OrderExplorerFileName(
            IOrderedEnumerable<BatchFileItem> source,
            bool ascending)
        {
            return ascending
                ? source.ThenBy(item => item.FileName, ExplorerFileNameComparer)
                : source.ThenByDescending(item => item.FileName, ExplorerFileNameComparer);
        }

        private static IOrderedEnumerable<BatchFileItem> OrderText(
            IOrderedEnumerable<BatchFileItem> source,
            Func<BatchFileItem, string> selector,
            bool ascending)
        {
            return ascending
                ? source.ThenBy(selector, StringComparer.OrdinalIgnoreCase)
                : source.ThenByDescending(selector, StringComparer.OrdinalIgnoreCase);
        }

        private static IOrderedEnumerable<BatchFileItem> OrderNumber<T>(
            IOrderedEnumerable<BatchFileItem> source,
            Func<BatchFileItem, T> selector,
            bool ascending)
        {
            return ascending ? source.ThenBy(selector) : source.ThenByDescending(selector);
        }

        private static long ParseLong(string value)
        {
            return long.TryParse(value, out long result) ? result : long.MinValue;
        }

        private static double ParseDimensionArea(string dimensions)
        {
            if (string.IsNullOrWhiteSpace(dimensions)) return 0;
            Match match = Regex.Match(dimensions, @"([0-9]+(?:\.[0-9]+)?)\s*[xX*×]\s*([0-9]+(?:\.[0-9]+)?)");
            if (!match.Success ||
                !double.TryParse(match.Groups[1].Value, out double width) ||
                !double.TryParse(match.Groups[2].Value, out double height))
            {
                return 0;
            }

            return width * height;
        }
    }
}
