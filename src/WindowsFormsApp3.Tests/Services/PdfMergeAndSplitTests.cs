using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using iText.IO.Font;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using WindowsFormsApp3.Helpers;
using WindowsFormsApp3.Services;
using Xunit;
using Path = System.IO.Path;

namespace WindowsFormsApp3.Tests.Services
{
    public class PdfMergeAndSplitTests : IDisposable
    {
        private readonly string _tempDir;

        public PdfMergeAndSplitTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "PrepressPdfMergeSplitTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, true);
            }
            catch
            {
                // 清理临时目录失败不影响测试结果
            }
        }

        [Fact]
        public void ApplyRenameRule_SupportsKeepOriginalPrefixSuffixReplaceAndSanitize()
        {
            // 1. 留空保持原名（含小数点不误截断）
            var emptyRule = new PdfSplitRenameRule();
            Assert.Equal("订单90.5x54.pdf", PdfMergeManifestHelper.ApplyRenameRule("订单90.5x54.pdf", emptyRule));

            // 2. 前缀 + 后缀 + 查找替换
            var rule = new PdfSplitRenameRule
            {
                Prefix = "已处理_",
                Suffix = "_OK",
                FindText = "_未转曲",
                ReplaceText = ""
            };
            Assert.Equal("已处理_客户A_名片_OK.pdf", PdfMergeManifestHelper.ApplyRenameRule("客户A_名片_未转曲.pdf", rule));

            // 3. 自动清洗 Windows 非法字符
            var badCharRule = new PdfSplitRenameRule { Prefix = "A/B:" };
            Assert.Equal("A_B_测试_文件.pdf", PdfMergeManifestHelper.ApplyRenameRule("测试*文件.pdf", badCharRule));
        }

        [Fact]
        public void SortMergeItemsByFinishedSize_GroupsSameSizeAndPlacesUndetectedLast()
        {
            var items = new List<PdfMergeFileItem>
            {
                new PdfMergeFileItem { FileName = "B_120x80.pdf", FinishedSize = new SizeF(120, 80), IsFinishedSizeDetected = true },
                new PdfMergeFileItem { FileName = "无尺寸.pdf", FinishedSize = null, IsFinishedSizeDetected = true },
                new PdfMergeFileItem { FileName = "C_90x54.pdf", FinishedSize = new SizeF(90, 54), IsFinishedSizeDetected = true },
                new PdfMergeFileItem { FileName = "A_120x80.pdf", FinishedSize = new SizeF(120, 80), IsFinishedSizeDetected = true },
                new PdfMergeFileItem { FileName = "D_90x54.pdf", FinishedSize = new SizeF(90, 54), IsFinishedSizeDetected = true }
            };

            var asc = PdfSplitService.SortMergeItemsByFinishedSize(items, ascending: true);
            Assert.Equal(new[] { "C_90x54.pdf", "D_90x54.pdf", "A_120x80.pdf", "B_120x80.pdf", "无尺寸.pdf" },
                asc.Select(x => x.FileName).ToArray());

            var desc = PdfSplitService.SortMergeItemsByFinishedSize(items, ascending: false);
            Assert.Equal(new[] { "A_120x80.pdf", "B_120x80.pdf", "C_90x54.pdf", "D_90x54.pdf", "无尺寸.pdf" },
                desc.Select(x => x.FileName).ToArray());
        }

        [Fact]
        public async Task DetectFinishedSizeFromContentAsync_ReadsFinishedSizeFromPdfText()
        {
            string pdfWithSize = Path.Combine(_tempDir, "带成品尺寸.pdf");
            string pdfWithoutSize = Path.Combine(_tempDir, "无尺寸标注.pdf");

            CreateTestPdf(pdfWithSize, 2, "成品尺寸: 90x54mm");
            CreateTestPdf(pdfWithoutSize, 1, "普通测试页面内容");

            var service = new PdfSplitService();
            var detected = await service.DetectFinishedSizeFromContentAsync(pdfWithSize);
            var notDetected = await service.DetectFinishedSizeFromContentAsync(pdfWithoutSize);

            Assert.True(detected.HasValue);
            Assert.Equal(90f, detected.Value.Width, 1);
            Assert.Equal(54f, detected.Value.Height, 1);
            Assert.False(notDetected.HasValue);
        }

        [Fact]
        public void EndToEnd_MergeEmbedsManifest_AndSplitsBackWithRenameRule()
        {
            string src1 = Path.Combine(_tempDir, "客户A_名片正面_未转曲.pdf");
            string src2 = Path.Combine(_tempDir, "客户B_折页内芯_未转曲.pdf");
            CreateTestPdf(src1, 2, "成品尺寸: 90x54mm");
            CreateTestPdf(src2, 3, "成品尺寸: 120x80mm");

            var service = new PdfSplitService();
            var item1 = service.ReadMergeItemInfo(src1);
            var item2 = service.ReadMergeItemInfo(src2);

            string mergedPath = Path.Combine(_tempDir, "合批待处理.pdf");
            string storePath = Path.Combine(_tempDir, "local-manifests.json");

            // 1. 合并 PDF（写入 PDF 内嵌属性 + 本地账本）
            var mergeResult = service.MergePdfFiles(
                new List<PdfMergeFileItem> { item1, item2 },
                mergedPath,
                manifestStorePath: storePath);

            Assert.True(mergeResult.Success);
            Assert.Equal(5, mergeResult.TotalPages);
            Assert.Equal(2, mergeResult.MergedFileCount);
            Assert.True(File.Exists(mergeResult.OutputPath));

            // 2. 模拟用户移动到新目录并改名（测试 PDF 内嵌账本仍可自动恢复）
            string movedPath = Path.Combine(_tempDir, "PitStop处理完成_副本.pdf");
            File.Copy(mergeResult.OutputPath, movedPath);

            var recoveredManifest = PdfMergeManifestHelper.TryFindManifestForPdf(movedPath, storePath);
            Assert.NotNull(recoveredManifest);
            Assert.Equal(2, recoveredManifest.Items.Count);
            Assert.Equal("客户A_名片正面_未转曲.pdf", recoveredManifest.Items[0].FileName);
            Assert.Equal(2, recoveredManifest.Items[0].PageCount);
            Assert.Equal("客户B_折页内芯_未转曲.pdf", recoveredManifest.Items[1].FileName);
            Assert.Equal(3, recoveredManifest.Items[1].PageCount);

            // 3. 套用重命名规则并拆分回独立 PDF
            var renameRule = new PdfSplitRenameRule
            {
                Prefix = "已处理_",
                FindText = "_未转曲",
                ReplaceText = ""
            };
            var splitInfos = recoveredManifest.Items.Select((x, idx) => new SplitFileInfo
            {
                FileName = PdfMergeManifestHelper.ApplyRenameRule(x.FileName, renameRule, idx + 1),
                PageCount = x.PageCount
            }).ToList();

            var ranges = service.CalculatePageRanges(splitInfos);
            // 额外追加一条超页记录，验证明细结果能准确区分成功与跳过
            ranges.Add(new PageRangeInfo
            {
                Index = 3,
                OutputFileName = "超页文件.pdf",
                StartPage = 6,
                EndPage = 8
            });

            string splitOutDir = Path.Combine(_tempDir, "已拆分");
            var splitResult = service.SplitPdfByPageRangesDetailed(movedPath, splitOutDir, ranges);

            Assert.True(splitResult.Completed);
            Assert.Equal(2, splitResult.SucceededCount);
            Assert.Equal(1, splitResult.SkippedCount);
            Assert.Equal(0, splitResult.FailedCount);

            string out1 = Path.Combine(splitOutDir, "已处理_客户A_名片正面.pdf");
            string out2 = Path.Combine(splitOutDir, "已处理_客户B_折页内芯.pdf");
            Assert.True(File.Exists(out1));
            Assert.True(File.Exists(out2));
            Assert.Equal(2, service.GetSourcePageCount(out1));
            Assert.Equal(3, service.GetSourcePageCount(out2));
        }

        [Fact]
        public void ReadSplitInfoWithOrderFromFile_TwoColumnCsv_ReadsSuccessfully()
        {
            string csvPath = Path.Combine(_tempDir, "two_cols.csv");
            File.WriteAllText(csvPath, "文件名,页数\r\n文件A,2\r\n文件B,4\r\n", Encoding.UTF8);

            var helper = new PdfSplitExcelHelper();
            var rows = helper.ReadSplitInfoWithOrderFromFile(csvPath);

            Assert.Equal(2, rows.Count);
            Assert.Equal("文件A", rows[0].FileName);
            Assert.Equal(2, rows[0].PageCount);
            Assert.Equal("文件B", rows[1].FileName);
            Assert.Equal(4, rows[1].PageCount);
        }

        private static void CreateTestPdf(string path, int pageCount, string textContent)
        {
            string fontPath = FindChineseFontPath();
            using (var writer = new PdfWriter(path))
            using (var pdf = new PdfDocument(writer))
            {
                PdfFont font = !string.IsNullOrEmpty(fontPath)
                    ? PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.PREFER_EMBEDDED)
                    : PdfFontFactory.CreateFont(StandardFonts.HELVETICA);

                for (int i = 0; i < pageCount; i++)
                {
                    var page = pdf.AddNewPage(PageSize.A6);
                    var canvas = new PdfCanvas(page);
                    canvas.BeginText()
                        .SetFontAndSize(font, 12)
                        .MoveText(20, 200)
                        .ShowText($"{textContent} (Page {i + 1})")
                        .EndText();
                }
            }
        }

        private static string FindChineseFontPath()
        {
            string[] candidates =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "simhei.ttf"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "simsun.ttc") + ",0",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyh.ttc") + ",0"
            };

            foreach (string candidate in candidates)
            {
                string fileOnly = candidate.Contains(",") ? candidate.Substring(0, candidate.IndexOf(',')) : candidate;
                if (File.Exists(fileOnly))
                    return candidate;
            }
            return null;
        }
    }
}
