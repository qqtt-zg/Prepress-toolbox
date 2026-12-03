using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Services
{
    internal enum BatchQuantityPageCheckStatus
    {
        Mismatch,
        NotChecked,
        Match
    }

    internal sealed class BatchQuantityPageCheckResult
    {
        public int RowNumber { get; set; }
        public string FileName { get; set; }
        public string EncodedQuantity { get; set; }
        public int? PageCount { get; set; }
        public BatchQuantityPageCheckStatus Status { get; set; }
        public string Detail { get; set; }
    }

    /// <summary>重新读取所选 PDF 的页数并核对文件名编码，仅读取文件。</summary>
    internal static class BatchQuantityPageCheckService
    {
        internal static List<BatchQuantityPageCheckResult> Check(
            IReadOnlyList<(int RowNumber, string FileName, string FilePath)> files,
            IReadOnlyList<string> units)
        {
            var pageCounts = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
            var results = new List<BatchQuantityPageCheckResult>(files.Count);
            foreach (var file in files)
            {
                int? pages = null;
                bool isPdf = !string.IsNullOrWhiteSpace(file.FilePath) &&
                    string.Equals(Path.GetExtension(file.FilePath), ".pdf", StringComparison.OrdinalIgnoreCase);
                if (isPdf && !pageCounts.TryGetValue(file.FilePath, out pages))
                {
                    pages = IText7PdfTools.GetPageCount(file.FilePath);
                    pageCounts[file.FilePath] = pages;
                }

                string name = file.FileName ?? Path.GetFileName(file.FilePath);
                var extraction = BatchQuantityExtractionService.ExtractSingleQuantity(name, units);
                var result = new BatchQuantityPageCheckResult
                {
                    RowNumber = file.RowNumber,
                    FileName = name,
                    EncodedQuantity = extraction.Status == QuantityExtractionStatus.MultipleMatches
                        ? string.Join("、", extraction.MatchedTokens) : extraction.Quantity,
                    PageCount = pages > 0 ? pages : null,
                    Status = BatchQuantityPageCheckStatus.NotChecked
                };

                if (extraction.Status == QuantityExtractionStatus.MultipleMatches)
                {
                    result.Detail = "文件名匹配到多个数量";
                }
                else if (extraction.Status == QuantityExtractionStatus.NoMatch)
                {
                    result.Detail = "文件名未匹配到数量";
                }
                else if (!long.TryParse(extraction.Quantity, out long encoded) || encoded <= 0)
                {
                    result.Detail = "编码数量须为有效正整数";
                }
                else if (!result.PageCount.HasValue)
                {
                    result.Detail = isPdf ? "无法读取 PDF 页数" : "文件不是 PDF";
                }
                else
                {
                    result.Status = encoded == result.PageCount.Value
                        ? BatchQuantityPageCheckStatus.Match : BatchQuantityPageCheckStatus.Mismatch;
                    if (result.Status == BatchQuantityPageCheckStatus.Mismatch)
                    {
                        long difference = encoded - result.PageCount.Value;
                        result.Detail = difference > 0 ? $"编码比页数多 {difference}" : $"编码比页数少 {-difference}";
                    }
                    else
                    {
                        result.Detail = "编码与页数一致";
                    }
                }
                results.Add(result);
            }
            return results.OrderBy(result => result.Status).ToList();
        }
    }
}
