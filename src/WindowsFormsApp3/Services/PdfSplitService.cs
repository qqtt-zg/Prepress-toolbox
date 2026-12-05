using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using iText.Kernel.Pdf;
using WindowsFormsApp3.Helpers;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Services
{
    /// <summary>
    /// PDF拆分信息
    /// </summary>
    public class SplitFileInfo
    {
        /// <summary>
        /// 输出文件名
        /// </summary>
        public string FileName { get; set; }

        /// <summary>
        /// 总页数
        /// </summary>
        public int PageCount { get; set; }
    }

    /// <summary>
    /// 页数范围信息
    /// </summary>
    public class PageRangeInfo
    {
        /// <summary>
        /// 序号（1-based）
        /// </summary>
        public int Index { get; set; }

        /// <summary>
        /// 输出文件名
        /// </summary>
        public string OutputFileName { get; set; }

        /// <summary>
        /// 起始页（1-based）
        /// </summary>
        public int StartPage { get; set; }

        /// <summary>
        /// 结束页（1-based）
        /// </summary>
        public int EndPage { get; set; }

        /// <summary>
        /// 页数
        /// </summary>
        public int PageCount => EndPage - StartPage + 1;
    }

    /// <summary>
    /// 待合并 PDF 文件项
    /// </summary>
    public class PdfMergeFileItem
    {
        /// <summary>
        /// 源文件完整路径
        /// </summary>
        public string FilePath { get; set; }

        /// <summary>
        /// 原文件名（含 .pdf）
        /// </summary>
        public string FileName { get; set; }

        /// <summary>
        /// 页数
        /// </summary>
        public int PageCount { get; set; }

        /// <summary>
        /// 页面尺寸文本（如 94 × 58 mm）
        /// </summary>
        public string PageSizeText { get; set; } = "—";

        /// <summary>
        /// 是否已执行过内容成品尺寸识别
        /// </summary>
        public bool IsFinishedSizeDetected { get; set; }

        /// <summary>
        /// 从 PDF 内容中识别到的成品尺寸（毫米）
        /// </summary>
        public SizeF? FinishedSize { get; set; }

        /// <summary>
        /// 成品尺寸展示文本
        /// </summary>
        public string FinishedSizeDisplay => !IsFinishedSizeDetected
            ? "未识别"
            : (FinishedSize.HasValue ? PitStopFinishedSizeService.Format(FinishedSize.Value) : "未识别");
    }

    /// <summary>
    /// PDF 合并执行结果
    /// </summary>
    public class PdfMergeResult
    {
        public bool Success { get; set; }
        public string OutputPath { get; set; }
        public int TotalPages { get; set; }
        public int MergedFileCount { get; set; }
        public PdfMergeManifest Manifest { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// 单个文件拆分状态
    /// </summary>
    public enum PdfSplitItemStatus
    {
        Succeeded,
        Skipped,
        Failed
    }

    /// <summary>
    /// 单条拆分明细结果
    /// </summary>
    public class PdfSplitItemResult
    {
        public int Index { get; set; }
        public string OutputFileName { get; set; }
        public string OutputPath { get; set; }
        public int StartPage { get; set; }
        public int EndPage { get; set; }
        public PdfSplitItemStatus Status { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// 批量拆分汇总结果
    /// </summary>
    public class PdfSplitExecutionResult
    {
        public bool Completed { get; set; }
        public int TotalCount => Items.Count;
        public int SucceededCount => Items.Count(i => i.Status == PdfSplitItemStatus.Succeeded);
        public int SkippedCount => Items.Count(i => i.Status == PdfSplitItemStatus.Skipped);
        public int FailedCount => Items.Count(i => i.Status == PdfSplitItemStatus.Failed);
        public string ErrorMessage { get; set; }
        public List<PdfSplitItemResult> Items { get; set; } = new List<PdfSplitItemResult>();
    }

    /// <summary>
    /// PDF拆分服务
    /// 使用iText7实现PDF按页数范围拆分
    /// </summary>
    public class PdfSplitService
    {
        /// <summary>
        /// 页面复制排列模式
        /// </summary>
        public enum PageCopyPattern
        {
            /// <summary>
            /// 连续重复模式 (111222333)：每页重复N次后再复制下一页
            /// </summary>
            ContinuousRepeat = 0,

            /// <summary>
            /// 交替循环模式 (123123123)：按顺序循环复制所有页面N次
            /// </summary>
            AlternatingCycle = 1
        }
        /// <summary>
        /// 计算页数范围（根据文件名和页数列表，自动累计）
        /// </summary>
        /// <param name="fileInfos">文件信息列表</param>
        /// <returns>页数范围列表</returns>
        public List<PageRangeInfo> CalculatePageRanges(List<SplitFileInfo> fileInfos)
        {
            var pageRanges = new List<PageRangeInfo>();

            if (fileInfos == null || fileInfos.Count == 0)
                return pageRanges;

            int currentPage = 1;
            for (int i = 0; i < fileInfos.Count; i++)
            {
                var info = fileInfos[i];
                if (info.PageCount <= 0)
                    continue;

                var range = new PageRangeInfo
                {
                    Index = i + 1,
                    OutputFileName = info.FileName,
                    StartPage = currentPage,
                    EndPage = currentPage + info.PageCount - 1
                };

                pageRanges.Add(range);
                currentPage += info.PageCount;
            }

            return pageRanges;
        }

        /// <summary>
        /// 获取源PDF的总页数
        /// </summary>
        /// <param name="sourcePdfPath">源PDF路径</param>
        /// <returns>总页数，失败返回null</returns>
        public int? GetSourcePageCount(string sourcePdfPath)
        {
            return IText7PdfTools.GetPageCount(sourcePdfPath);
        }

        /// <summary>
        /// 根据页数范围列表拆分PDF
        /// </summary>
        /// <param name="sourcePdfPath">源PDF路径</param>
        /// <param name="outputDir">输出目录</param>
        /// <param name="pageRanges">页数范围列表</param>
        /// <param name="progressCallback">进度回调 (current, total, message)</param>
        /// <returns>是否全部成功</returns>
        public bool SplitPdfByPageRanges(string sourcePdfPath, string outputDir, List<PageRangeInfo> pageRanges, Action<int, int, string> progressCallback = null)
        {
            return SplitPdfByPageRanges(sourcePdfPath, outputDir, pageRanges, CancellationToken.None, progressCallback);
        }

        /// <summary>
        /// 根据页数范围列表拆分PDF（支持取消）
        /// </summary>
        /// <param name="sourcePdfPath">源PDF路径</param>
        /// <param name="outputDir">输出目录</param>
        /// <param name="pageRanges">页数范围列表</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <param name="progressCallback">进度回调 (current, total, message)</param>
        /// <returns>是否全部成功</returns>
        public bool SplitPdfByPageRanges(string sourcePdfPath, string outputDir, List<PageRangeInfo> pageRanges, CancellationToken cancellationToken, Action<int, int, string> progressCallback = null)
        {
            var detailed = SplitPdfByPageRangesDetailed(sourcePdfPath, outputDir, pageRanges, cancellationToken, progressCallback);
            return detailed.Completed && detailed.FailedCount == 0;
        }

        /// <summary>
        /// 根据页数范围列表拆分PDF并返回逐条明细结果（支持取消与文件名安全清洗）
        /// </summary>
        public PdfSplitExecutionResult SplitPdfByPageRangesDetailed(
            string sourcePdfPath,
            string outputDir,
            List<PageRangeInfo> pageRanges,
            CancellationToken cancellationToken = default,
            Action<int, int, string> progressCallback = null)
        {
            var result = new PdfSplitExecutionResult();

            if (string.IsNullOrEmpty(sourcePdfPath) || !File.Exists(sourcePdfPath))
            {
                result.ErrorMessage = $"源文件不存在: {sourcePdfPath}";
                LogHelper.Error($"PDF拆分失败：{result.ErrorMessage}");
                return result;
            }

            if (pageRanges == null || pageRanges.Count == 0)
            {
                result.ErrorMessage = "页数范围列表为空";
                LogHelper.Error($"PDF拆分失败：{result.ErrorMessage}");
                return result;
            }

            if (string.IsNullOrEmpty(outputDir))
            {
                outputDir = Path.GetDirectoryName(sourcePdfPath);
            }

            try
            {
                if (!Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }

                int? totalSourcePages = GetSourcePageCount(sourcePdfPath);
                if (!totalSourcePages.HasValue)
                {
                    result.ErrorMessage = $"无法读取源PDF页数: {sourcePdfPath}";
                    LogHelper.Error($"PDF拆分失败：{result.ErrorMessage}");
                    return result;
                }

                int totalFiles = pageRanges.Count;
                int currentFile = 0;

                LogHelper.Info($"开始拆分PDF - 源文件: {sourcePdfPath}, 总页数: {totalSourcePages}, 将拆分为: {totalFiles} 个文件");

                using (var stream = new FileStream(sourcePdfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (PdfReader reader = new PdfReader(stream))
                using (PdfDocument sourceDocument = new PdfDocument(reader))
                {
                    foreach (var range in pageRanges)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        currentFile++;

                        // 验证页数范围
                        if (range.StartPage < 1 || range.EndPage < range.StartPage || range.EndPage > totalSourcePages.Value)
                        {
                            string skipMsg = $"页数范围 {range.StartPage}-{range.EndPage} 超出源文件范围 (1-{totalSourcePages})";
                            LogHelper.Warn($"文件 {range.Index} ({range.OutputFileName}) {skipMsg}，跳过");
                            result.Items.Add(new PdfSplitItemResult
                            {
                                Index = range.Index,
                                OutputFileName = range.OutputFileName,
                                StartPage = range.StartPage,
                                EndPage = range.EndPage,
                                Status = PdfSplitItemStatus.Skipped,
                                Message = skipMsg
                            });
                            progressCallback?.Invoke(currentFile, totalFiles, $"跳过 {range.OutputFileName}：页数范围超出");
                            continue;
                        }

                        // 清洗非法文件名字符并确保 .pdf 扩展名
                        string baseName = PdfMergeManifestHelper.StripPdfExtension(range.OutputFileName);
                        string cleanBase = PdfMergeManifestHelper.SanitizeFileName(baseName);
                        if (string.IsNullOrWhiteSpace(cleanBase))
                        {
                            cleanBase = $"文件_{range.Index:D2}";
                        }
                        string outputFileName = PdfMergeManifestHelper.EnsurePdfExtension(cleanBase);
                        string outputPath = GetUniqueFilePath(Path.Combine(outputDir, outputFileName));

                        try
                        {
                            using (PdfWriter writer = new PdfWriter(outputPath))
                            using (PdfDocument outputDocument = new PdfDocument(writer))
                            {
                                sourceDocument.CopyPagesTo(range.StartPage, range.EndPage, outputDocument);
                                outputDocument.Close();
                            }

                            LogHelper.Info($"PDF拆分成功 - 文件 {currentFile}/{totalFiles}: {outputPath} (页数: {range.StartPage}-{range.EndPage})");
                            result.Items.Add(new PdfSplitItemResult
                            {
                                Index = range.Index,
                                OutputFileName = Path.GetFileName(outputPath),
                                OutputPath = outputPath,
                                StartPage = range.StartPage,
                                EndPage = range.EndPage,
                                Status = PdfSplitItemStatus.Succeeded,
                                Message = "成功"
                            });
                            progressCallback?.Invoke(currentFile, totalFiles, $"已生成 {Path.GetFileName(outputPath)}");
                        }
                        catch (Exception ex)
                        {
                            LogHelper.Error($"PDF拆分失败 - 文件: {outputPath}, 错误: {ex.Message}");
                            result.Items.Add(new PdfSplitItemResult
                            {
                                Index = range.Index,
                                OutputFileName = outputFileName,
                                OutputPath = outputPath,
                                StartPage = range.StartPage,
                                EndPage = range.EndPage,
                                Status = PdfSplitItemStatus.Failed,
                                Message = ex.Message
                            });
                            progressCallback?.Invoke(currentFile, totalFiles, $"失败: {outputFileName}");
                        }
                    }
                }

                result.Completed = true;
                LogHelper.Info($"PDF拆分完成 - 成功: {result.SucceededCount}, 跳过: {result.SkippedCount}, 失败: {result.FailedCount}");
                return result;
            }
            catch (OperationCanceledException)
            {
                LogHelper.Info("PDF拆分操作已取消");
                throw;
            }
            catch (Exception ex)
            {
                result.ErrorMessage = ex.Message;
                LogHelper.Error($"PDF拆分异常 - 源文件: {sourcePdfPath}, 错误: {ex.Message}");
                return result;
            }
        }

        /// <summary>
        /// 快速读取单个待合并 PDF 的基础信息（页数与首页页面尺寸，不解析文本内容）
        /// </summary>
        public PdfMergeFileItem ReadMergeItemInfo(string pdfPath)
        {
            if (string.IsNullOrWhiteSpace(pdfPath) || !File.Exists(pdfPath))
                return null;

            int pageCount = GetSourcePageCount(pdfPath) ?? 0;
            string pageSizeText = "—";
            try
            {
                if (IText7PdfTools.GetFirstPageSize(pdfPath, out double widthMm, out double heightMm)
                    && widthMm > 0 && heightMm > 0)
                {
                    pageSizeText = $"{widthMm:0.##} × {heightMm:0.##} mm";
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"读取 PDF 页面尺寸失败 ({Path.GetFileName(pdfPath)}): {ex.Message}");
            }

            return new PdfMergeFileItem
            {
                FilePath = pdfPath,
                FileName = Path.GetFileName(pdfPath),
                PageCount = pageCount,
                PageSizeText = pageSizeText,
                IsFinishedSizeDetected = false,
                FinishedSize = null
            };
        }

        /// <summary>
        /// 从 PDF 页面内容中异步识别成品尺寸（复用 PitStopFinishedSizeService + Poppler 文字回退）
        /// 优先检查第 1 页，未识别且多页时再检查第 2 页
        /// </summary>
        public async Task<SizeF?> DetectFinishedSizeFromContentAsync(string pdfPath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(pdfPath) || !File.Exists(pdfPath))
                return null;

            int maxPagesToInspect = Math.Min(2, GetSourcePageCount(pdfPath) ?? 1);
            for (int pageNum = 1; pageNum <= maxPagesToInspect; pageNum++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var page = PdfRegionTextExtractor.Read(pdfPath, pageNum, cancellationToken);
                    page = await PitStopPopplerTextReader.RecoverAsync(pdfPath, page, cancellationToken).ConfigureAwait(false);
                    var found = PitStopFinishedSizeService.FindExpectedSize(page.Lines.Select(line => line.Text));
                    if (found.HasValue)
                    {
                        return found.Value;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    LogHelper.Debug($"识别 PDF 内容成品尺寸失败 ({Path.GetFileName(pdfPath)} P{pageNum}): {ex.Message}");
                }
            }

            return null;
        }

        /// <summary>
        /// 按内容成品尺寸排序待合并文件列表
        /// 已识别的排在前面（按宽 → 高 → 文件名），未识别的统一排在末尾
        /// </summary>
        public static List<PdfMergeFileItem> SortMergeItemsByFinishedSize(IEnumerable<PdfMergeFileItem> items, bool ascending = true)
        {
            if (items == null)
                return new List<PdfMergeFileItem>();

            var list = items.ToList();
            int dir = ascending ? 1 : -1;

            list.Sort((a, b) =>
            {
                bool hasA = a.FinishedSize.HasValue;
                bool hasB = b.FinishedSize.HasValue;

                if (hasA && !hasB) return -1;
                if (!hasA && hasB) return 1;
                if (!hasA && !hasB)
                    return StringComparer.CurrentCultureIgnoreCase.Compare(a.FileName, b.FileName);

                // 按宽比较（保留 0.1mm 容差，避免浮点微差拆散同尺寸组）
                double diffW = a.FinishedSize.Value.Width - b.FinishedSize.Value.Width;
                if (Math.Abs(diffW) > 0.1)
                    return (diffW < 0 ? -1 : 1) * dir;

                double diffH = a.FinishedSize.Value.Height - b.FinishedSize.Value.Height;
                if (Math.Abs(diffH) > 0.1)
                    return (diffH < 0 ? -1 : 1) * dir;

                return StringComparer.CurrentCultureIgnoreCase.Compare(a.FileName, b.FileName);
            });

            return list;
        }

        /// <summary>
        /// 使用 iText 9 按顺序将多个 PDF 合并为一个大 PDF，并自动写入双保险合并账本（PDF 内嵌属性 + 本地历史记录）
        /// </summary>
        public PdfMergeResult MergePdfFiles(
            List<PdfMergeFileItem> sourceItems,
            string outputPdfPath,
            CancellationToken cancellationToken = default,
            Action<int, int, string> progressCallback = null,
            string manifestStorePath = null)
        {
            var result = new PdfMergeResult();

            if (sourceItems == null || sourceItems.Count == 0)
            {
                result.ErrorMessage = "待合并的 PDF 列表为空";
                return result;
            }

            if (string.IsNullOrWhiteSpace(outputPdfPath))
            {
                result.ErrorMessage = "输出文件路径为空";
                return result;
            }

            string finalOutputPath = null;
            try
            {
                string outputDir = Path.GetDirectoryName(outputPdfPath);
                if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }

                // 避免覆盖已有同名文件
                finalOutputPath = GetUniqueFilePath(outputPdfPath);
                var manifestItems = new List<SplitFileInfo>();
                int totalPages = 0;
                int totalCount = sourceItems.Count;

                LogHelper.Info($"开始合并 PDF - 文件数: {totalCount}, 目标: {finalOutputPath}");

                using (var writer = new PdfWriter(finalOutputPath))
                using (var mergedDoc = new PdfDocument(writer))
                {
                    for (int i = 0; i < totalCount; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var item = sourceItems[i];
                        if (string.IsNullOrWhiteSpace(item.FilePath) || !File.Exists(item.FilePath))
                        {
                            throw new FileNotFoundException($"待合并的源文件不存在: {item.FileName}", item.FilePath);
                        }

                        using (var srcStream = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var reader = new PdfReader(srcStream))
                        using (var srcDoc = new PdfDocument(reader))
                        {
                            int pageCount = srcDoc.GetNumberOfPages();
                            if (pageCount <= 0)
                                continue;

                            srcDoc.CopyPagesTo(1, pageCount, mergedDoc);
                            totalPages += pageCount;

                            manifestItems.Add(new SplitFileInfo
                            {
                                FileName = string.IsNullOrWhiteSpace(item.FileName)
                                    ? Path.GetFileName(item.FilePath)
                                    : item.FileName,
                                PageCount = pageCount
                            });

                            progressCallback?.Invoke(i + 1, totalCount, $"已合并 ({i + 1}/{totalCount}): {item.FileName}");
                        }
                    }

                    // 构造合并账本并写入 PDF 自定义属性
                    var manifest = new PdfMergeManifest
                    {
                        MergedFilePath = finalOutputPath,
                        MergedFileName = Path.GetFileName(finalOutputPath),
                        CreatedAt = DateTime.Now,
                        TotalPages = totalPages,
                        Items = manifestItems
                    };

                    mergedDoc.GetDocumentInfo().SetMoreInfo(
                        PdfMergeManifestHelper.PdfMetadataKey,
                        PdfMergeManifestHelper.SerializeManifest(manifest));

                    mergedDoc.Close();

                    // 同时写入本地历史记录（双保险）
                    PdfMergeManifestHelper.SaveToLocalStore(manifest, manifestStorePath);

                    result.Success = true;
                    result.OutputPath = finalOutputPath;
                    result.TotalPages = totalPages;
                    result.MergedFileCount = manifestItems.Count;
                    result.Manifest = manifest;
                }

                LogHelper.Info($"PDF 合并完成 - 输出: {result.OutputPath}, 合并文件数: {result.MergedFileCount}, 总页数: {result.TotalPages}");
                return result;
            }
            catch (OperationCanceledException)
            {
                LogHelper.Info("PDF 合并操作已取消");
                try
                {
                    if (!string.IsNullOrEmpty(finalOutputPath) && File.Exists(finalOutputPath))
                        File.Delete(finalOutputPath);
                }
                catch (Exception) { }
                throw;
            }
            catch (Exception ex)
            {
                result.ErrorMessage = ex.Message;
                LogHelper.Error($"PDF 合并失败: {ex.Message}");
                return result;
            }
        }

        /// <summary>
        /// 获取唯一的文件路径（如果文件已存在，添加序号）
        /// </summary>
        private string GetUniqueFilePath(string filePath)
        {
            if (!File.Exists(filePath))
                return filePath;

            string directory = Path.GetDirectoryName(filePath);
            string fileNameWithoutExt = Path.GetFileNameWithoutExtension(filePath);
            string extension = Path.GetExtension(filePath);

            int counter = 1;
            string newFilePath;
            do
            {
                newFilePath = Path.Combine(directory, $"{fileNameWithoutExt}_{counter}{extension}");
                counter++;
            } while (File.Exists(newFilePath));

            return newFilePath;
        }

        /// <summary>
        /// 按指定模式复制PDF页面（无取消支持）
        /// </summary>
        /// <param name="sourcePdfPath">源PDF路径</param>
        /// <param name="outputPdfPath">输出PDF路径</param>
        /// <param name="startPage">起始页（1-based，包含）</param>
        /// <param name="endPage">结束页（1-based，包含）</param>
        /// <param name="repeatCount">每页重复次数（最小为1）</param>
        /// <param name="pattern">排列模式</param>
        /// <param name="progressCallback">进度回调 (current, total, message)</param>
        /// <returns>是否复制成功</returns>
        public bool CopyPagesWithPattern(
            string sourcePdfPath,
            string outputPdfPath,
            int startPage,
            int endPage,
            int repeatCount,
            PageCopyPattern pattern,
            Action<int, int, string> progressCallback = null)
        {
            return CopyPagesWithPattern(sourcePdfPath, outputPdfPath, startPage, endPage, repeatCount, pattern, CancellationToken.None, progressCallback);
        }

        /// <summary>
        /// 按指定模式复制PDF页面（支持取消）
        /// </summary>
        /// <param name="sourcePdfPath">源PDF路径</param>
        /// <param name="outputPdfPath">输出PDF路径</param>
        /// <param name="startPage">起始页（1-based，包含）</param>
        /// <param name="endPage">结束页（1-based，包含）</param>
        /// <param name="repeatCount">每页重复次数（最小为1）</param>
        /// <param name="pattern">排列模式</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <param name="progressCallback">进度回调 (current, total, message)</param>
        /// <returns>是否复制成功</returns>
        public bool CopyPagesWithPattern(
            string sourcePdfPath,
            string outputPdfPath,
            int startPage,
            int endPage,
            int repeatCount,
            PageCopyPattern pattern,
            CancellationToken cancellationToken,
            Action<int, int, string> progressCallback = null)
        {
            // 1. 参数验证
            if (string.IsNullOrEmpty(sourcePdfPath) || !File.Exists(sourcePdfPath))
            {
                LogHelper.Error($"[CopyPagesWithPattern] 源文件不存在 - {sourcePdfPath}");
                return false;
            }

            if (string.IsNullOrEmpty(outputPdfPath))
            {
                LogHelper.Error("[CopyPagesWithPattern] 输出路径为空");
                return false;
            }

            if (startPage < 1)
            {
                LogHelper.Error($"[CopyPagesWithPattern] 起始页必须 >= 1，实际：{startPage}");
                return false;
            }

            if (endPage < startPage)
            {
                LogHelper.Error($"[CopyPagesWithPattern] 结束页必须 >= 起始页，起始页：{startPage}，结束页：{endPage}");
                return false;
            }

            if (repeatCount < 1)
            {
                LogHelper.Warn($"[CopyPagesWithPattern] 重复次数必须 >= 1，已修正为1，实际：{repeatCount}");
                repeatCount = 1;
            }

            // 2. 获取源PDF总页数并验证范围
            int? totalSourcePages = GetSourcePageCount(sourcePdfPath);
            if (!totalSourcePages.HasValue)
            {
                LogHelper.Error($"[CopyPagesWithPattern] 无法读取源PDF页数 - {sourcePdfPath}");
                return false;
            }

            if (endPage > totalSourcePages.Value)
            {
                LogHelper.Error($"[CopyPagesWithPattern] 结束页{endPage}超出源文件范围(1-{totalSourcePages.Value})");
                return false;
            }

            int pageCount = endPage - startPage + 1;
            int totalOutputPages = pageCount * repeatCount;

            LogHelper.Info($"[CopyPagesWithPattern] 开始复制 - 源：{sourcePdfPath}，页数范围：{startPage}-{endPage}，重复：{repeatCount}次，模式：{pattern}");

            try
            {
                using (PdfReader reader = new PdfReader(sourcePdfPath))
                using (PdfDocument sourceDocument = new PdfDocument(reader))
                using (PdfWriter writer = new PdfWriter(outputPdfPath))
                using (PdfDocument outputDocument = new PdfDocument(writer))
                {
                    switch (pattern)
                    {
                        case PageCopyPattern.ContinuousRepeat:
                            CopyPagesContinuousRepeat(sourceDocument, outputDocument, startPage, endPage, repeatCount, cancellationToken, progressCallback);
                            break;

                        case PageCopyPattern.AlternatingCycle:
                            CopyPagesAlternatingCycle(sourceDocument, outputDocument, startPage, endPage, repeatCount, cancellationToken, progressCallback);
                            break;

                        default:
                            LogHelper.Error($"[CopyPagesWithPattern] 未知的排列模式：{pattern}");
                            return false;
                    }

                    outputDocument.Close();
                }

                LogHelper.Info($"[CopyPagesWithPattern] 复制完成 - 输出：{outputPdfPath}，总页数：{totalOutputPages}");
                return true;
            }
            catch (OperationCanceledException)
            {
                LogHelper.Info("[CopyPagesWithPattern] 操作已取消");
                if (File.Exists(outputPdfPath))
                {
                    try { File.Delete(outputPdfPath); } catch (Exception) { }
                }
                throw;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[CopyPagesWithPattern] 复制异常 - {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 连续重复模式复制（111222333）
        /// </summary>
        private void CopyPagesContinuousRepeat(
            PdfDocument sourceDocument,
            PdfDocument outputDocument,
            int startPage,
            int endPage,
            int repeatCount,
            CancellationToken cancellationToken,
            Action<int, int, string> progressCallback)
        {
            int pageCount = endPage - startPage + 1;
            int totalOperations = pageCount * repeatCount;
            int currentOperation = 0;

            for (int pageNum = startPage; pageNum <= endPage; pageNum++)
            {
                for (int rep = 0; rep < repeatCount; rep++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    sourceDocument.CopyPagesTo(pageNum, pageNum, outputDocument);

                    currentOperation++;
                    progressCallback?.Invoke(currentOperation, totalOperations, $"复制第{pageNum}页 ({rep + 1}/{repeatCount})");
                }
            }
        }

        /// <summary>
        /// 交替循环模式复制（123123123）
        /// </summary>
        private void CopyPagesAlternatingCycle(
            PdfDocument sourceDocument,
            PdfDocument outputDocument,
            int startPage,
            int endPage,
            int repeatCount,
            CancellationToken cancellationToken,
            Action<int, int, string> progressCallback)
        {
            for (int cycle = 0; cycle < repeatCount; cycle++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                sourceDocument.CopyPagesTo(startPage, endPage, outputDocument);

                progressCallback?.Invoke(cycle + 1, repeatCount, $"完成第{cycle + 1}次循环 (共{repeatCount}次)");
            }
        }
    }
}
