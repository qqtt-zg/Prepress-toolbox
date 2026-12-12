using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using iText.IO.Font;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using WindowsFormsApp3.Forms.Panels;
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

        [Fact]
        public void SortMergeItems_SupportsFileNamePageSizePageCountAndInitialOrder()
        {
            var items = new List<PdfMergeFileItem>
            {
                new PdfMergeFileItem { InitialOrderIndex = 1, FileName = "B.pdf", PageWidthMm = 100, PageHeightMm = 150, PageCount = 3 },
                new PdfMergeFileItem { InitialOrderIndex = 2, FileName = "C.pdf", PageWidthMm = 49, PageHeightMm = 49, PageCount = 10 },
                new PdfMergeFileItem { InitialOrderIndex = 3, FileName = "A.pdf", PageWidthMm = 73, PageHeightMm = 31, PageCount = 1 }
            };

            Assert.Equal(new[] { "A.pdf", "B.pdf", "C.pdf" },
                PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.FileName, true).Select(x => x.FileName));
            Assert.Equal(new[] { "C.pdf", "B.pdf", "A.pdf" },
                PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.FileName, false).Select(x => x.FileName));

            Assert.Equal(new[] { "C.pdf", "A.pdf", "B.pdf" },
                PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.PageSize, true).Select(x => x.FileName));
            Assert.Equal(new[] { "B.pdf", "A.pdf", "C.pdf" },
                PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.PageSize, false).Select(x => x.FileName));

            Assert.Equal(new[] { "A.pdf", "B.pdf", "C.pdf" },
                PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.PageCount, true).Select(x => x.FileName));
            Assert.Equal(new[] { "C.pdf", "B.pdf", "A.pdf" },
                PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.PageCount, false).Select(x => x.FileName));

            var ascNames = PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.FileName, true);
            Assert.Equal(new[] { "B.pdf", "C.pdf", "A.pdf" },
                PdfSplitService.SortMergeItems(ascNames, PdfMergeSortColumn.None, true).Select(x => x.FileName));
        }

        [Fact]
        public void SortMergeItems_FileNameMatchesWindowsExplorerNaturalOrder()
        {
            var items = new[]
            {
                "690-10.pdf",
                "690-2.pdf",
                "690-100.pdf",
                "铭牌 10.pdf",
                "铭牌.pdf",
                "铭牌 2.pdf",
                "AB10.pdf",
                "ab2.pdf"
            }.Select(name => new PdfMergeFileItem { FileName = name }).ToList();

            var asc = PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.FileName, true)
                .Select(x => x.FileName).ToArray();
            Assert.Equal(new[]
            {
                "690-2.pdf",
                "690-10.pdf",
                "690-100.pdf",
                "ab2.pdf",
                "AB10.pdf",
                "铭牌.pdf",
                "铭牌 2.pdf",
                "铭牌 10.pdf"
            }, asc);

            var desc = PdfSplitService.SortMergeItems(items, PdfMergeSortColumn.FileName, false)
                .Select(x => x.FileName).ToArray();
            Assert.Equal(asc.Reverse().ToArray(), desc);
        }

        [Fact]
        public void TryParseFinishedSizeInput_SupportsCommonPrintFormatsUnitsAndClear()
        {
            Assert.True(PdfSplitService.TryParseFinishedSizeInput("45*45", out SizeF? s1));
            Assert.Equal(new SizeF(45f, 45f), s1);

            Assert.True(PdfSplitService.TryParseFinishedSizeInput("６９×２７ mm ▾", out SizeF? s2));
            Assert.Equal(new SizeF(69f, 27f), s2);

            Assert.True(PdfSplitService.TryParseFinishedSizeInput("4.5 x 3.2 厘米", out SizeF? s3));
            Assert.Equal(45f, s3.Value.Width, 1);
            Assert.Equal(32f, s3.Value.Height, 1);

            Assert.True(PdfSplitService.TryParseFinishedSizeInput("未识别", out SizeF? cleared));
            Assert.Null(cleared);

            Assert.False(PdfSplitService.TryParseFinishedSizeInput("abc", out _));
        }

        [Fact]
        public void MergePdfFilesByFinishedSize_CreatesSeparatePdfsWithIndependentManifests()
        {
            string f1 = Path.Combine(_tempDir, "名片_45x45_1.pdf");
            string f2 = Path.Combine(_tempDir, "外箱_69x27.pdf");
            string f3 = Path.Combine(_tempDir, "铭牌_45x45_2.pdf");
            string f4 = Path.Combine(_tempDir, "未识别_无字.pdf");
            CreateTestPdf(f1, 2, "成品尺寸: 45x45mm");
            CreateTestPdf(f2, 3, "成品尺寸: 69x27mm");
            CreateTestPdf(f3, 4, "成品尺寸: 45x45mm");
            CreateTestPdf(f4, 1, "纯图形无尺寸");

            var service = new PdfSplitService();
            var items = new List<PdfMergeFileItem>
            {
                service.ReadMergeItemInfo(f1),
                service.ReadMergeItemInfo(f2),
                service.ReadMergeItemInfo(f3),
                service.ReadMergeItemInfo(f4)
            };
            items[0].FinishedSize = new SizeF(45, 45);
            items[0].IsFinishedSizeDetected = true;
            items[1].FinishedSize = new SizeF(69, 27);
            items[1].IsFinishedSizeDetected = true;
            items[2].FinishedSize = new SizeF(45, 45);
            items[2].IsFinishedSizeDetected = true;
            items[3].FinishedSize = null;
            items[3].IsFinishedSizeDetected = true;

            string baseOutput = Path.Combine(_tempDir, "合批输出.pdf");
            string storePath = Path.Combine(_tempDir, "grouped-manifests.json");
            var result = service.MergePdfFilesByFinishedSize(items, baseOutput, manifestStorePath: storePath);

            Assert.True(result.Success);
            Assert.Equal(3, result.GroupResults.Count);
            Assert.Equal(10, result.TotalPages);
            Assert.Equal(4, result.MergedFileCount);

            var g45 = result.GroupResults.Single(g => !g.IsUnknownSize && g.SizeLabel.StartsWith("45"));
            Assert.Equal("合批输出_45×45mm.pdf", Path.GetFileName(g45.OutputPath));
            Assert.Equal(6, g45.TotalPages);
            Assert.Equal(new[] { "名片_45x45_1.pdf", "铭牌_45x45_2.pdf" },
                PdfMergeManifestHelper.TryFindManifestForPdf(g45.OutputPath, storePath).Items.Select(x => x.FileName).ToArray());

            var g69 = result.GroupResults.Single(g => !g.IsUnknownSize && g.SizeLabel.StartsWith("69"));
            Assert.Equal("合批输出_69×27mm.pdf", Path.GetFileName(g69.OutputPath));
            Assert.Equal(3, g69.TotalPages);

            var gUnk = result.GroupResults.Single(g => g.IsUnknownSize);
            Assert.Equal("合批输出_未识别尺寸.pdf", Path.GetFileName(gUnk.OutputPath));
            Assert.Equal(1, gUnk.TotalPages);
        }

        [UIFact]
        public async Task PdfSplitPanel_HeaderClicksSortAllColumns_SupportsManualSizeAndSchemeBGroupedMerge()
        {
            string outDir = Path.Combine(_tempDir, "merged_ui_out");
            Directory.CreateDirectory(outDir);
            string pB = Path.Combine(_tempDir, "B_2p.pdf");
            string pA = Path.Combine(_tempDir, "A_4p.pdf");
            string pC = Path.Combine(_tempDir, "C_1p.pdf");
            CreateTestPdfWithMmSize(pB, 2, "成品尺寸: 45x45mm", 49f, 49f);
            CreateTestPdfWithMmSize(pA, 4, "已转曲纯图稿件", 100f, 100f);
            CreateTestPdfWithMmSize(pC, 1, "成品尺寸: 69x27mm", 73f, 31f);

            using var host = new Form { Width = 1120, Height = 720 };
            using var panel = new PdfSplitPanel { Dock = DockStyle.Fill };
            host.Controls.Add(panel);
            host.Show();
            Application.DoEvents();

            var dgv = Assert.IsType<Krypton.Toolkit.KryptonDataGridView>(Assert.Single(panel.Controls.Find("_dgvMerge", true)));
            var txtOutName = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtMergeOutputName", true)));
            var txtOutDir = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtMergeOutputDir", true)));
            var btnDetect = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnDetectFinishedSize", true)));
            var switchWrap = Assert.Single(panel.Controls.Find("_mergeModeSwitchWrap", true));
            var btnModeBySize = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnMergeModeBySize", true)));
            var btnExec = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnExecuteMerge", true)));
            var previewLbl = Assert.Single(panel.Controls.Find("_lblMergeGroupPreview", true));

            panel.AddMergeFiles(new[] { pB, pA, pC });
            txtOutName.Text = "批次测试";
            txtOutDir.Text = outDir;

            // 1. 添加后默认即按资源管理器文件名升序排列，继续点击列头可切换升降序及其他列排序，点「顺序」可恢复导入原序
            int colIdxName = dgv.Columns["ColumnMergeFileName"].Index;
            int colIdxPageSize = dgv.Columns["ColumnMergePageSize"].Index;
            int colIdxPages = dgv.Columns["ColumnMergePageCount"].Index;
            int colIdxOrder = dgv.Columns["ColumnMergeIndex"].Index;

            Assert.Equal(new[] { "A_4p.pdf", "B_2p.pdf", "C_1p.pdf" },
                dgv.Rows.Cast<DataGridViewRow>().Select(r => r.Cells[colIdxName].Value?.ToString()).ToArray());

            panel.SortMergeByColumnHeaderIndex(colIdxName);
            Assert.Equal(new[] { "C_1p.pdf", "B_2p.pdf", "A_4p.pdf" },
                dgv.Rows.Cast<DataGridViewRow>().Select(r => r.Cells[colIdxName].Value?.ToString()).ToArray());

            panel.SortMergeByColumnHeaderIndex(colIdxName);
            Assert.Equal(new[] { "A_4p.pdf", "B_2p.pdf", "C_1p.pdf" },
                dgv.Rows.Cast<DataGridViewRow>().Select(r => r.Cells[colIdxName].Value?.ToString()).ToArray());

            panel.SortMergeByColumnHeaderIndex(colIdxPages);
            Assert.Equal(new[] { "C_1p.pdf", "B_2p.pdf", "A_4p.pdf" },
                dgv.Rows.Cast<DataGridViewRow>().Select(r => r.Cells[colIdxName].Value?.ToString()).ToArray());

            panel.SortMergeByColumnHeaderIndex(colIdxPageSize);
            Assert.Equal(new[] { "B_2p.pdf", "C_1p.pdf", "A_4p.pdf" },
                dgv.Rows.Cast<DataGridViewRow>().Select(r => r.Cells[colIdxName].Value?.ToString()).ToArray());

            panel.SortMergeByColumnHeaderIndex(colIdxOrder);
            Assert.Equal(new[] { "B_2p.pdf", "A_4p.pdf", "C_1p.pdf" },
                dgv.Rows.Cast<DataGridViewRow>().Select(r => r.Cells[colIdxName].Value?.ToString()).ToArray());

            // 2. 识别成品尺寸后，展开「成品尺寸」列与方案 B 模式切换胶囊
            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            onClick.Invoke(btnDetect, new object[] { EventArgs.Empty });
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline && (!btnDetect.Text.Contains("重新识别") || !btnExec.Enabled))
            {
                Application.DoEvents();
                await Task.Delay(25);
            }
            Assert.True(dgv.Columns["ColumnMergeFinishedSize"].Visible);
            Assert.True(switchWrap.Visible);
            Assert.Equal("未识别 ▾", dgv.Rows[1].Cells["ColumnMergeFinishedSize"].Value?.ToString());

            // 3. 给未识别的第 2 行（A_4p.pdf）手动填写尺寸 45*45，并验证成品尺寸列排序和去重可选清单
            Assert.True(panel.TryApplyFinishedSizeInput(1, "45*45", out _));
            Assert.Equal("45 × 45 mm ▾", dgv.Rows[1].Cells["ColumnMergeFinishedSize"].Value?.ToString());
            Assert.Equal(new[] { new SizeF(45f, 45f), new SizeF(69f, 27f) },
                PdfSplitService.CollectDistinctRecognizedSizes(
                    dgv.Rows.Cast<DataGridViewRow>().Select(r => (PdfMergeFileItem)r.Tag)));

            // 4. 切换到方案 B「按成品尺寸分别合并」，检查预览条与执行生成独立分组 PDF
            onClick.Invoke(btnModeBySize, new object[] { EventArgs.Empty });
            Application.DoEvents();
            Assert.Equal("按成品尺寸分别合并 (2 个文件)", btnExec.Text);
            Assert.Contains("批次测试_45×45mm.pdf(2个·6页)", previewLbl.Text);
            Assert.Contains("批次测试_69×27mm.pdf(1个·1页)", previewLbl.Text);

            await panel.ExecuteMergeAsync();
            string out45 = Path.Combine(outDir, "批次测试_45×45mm.pdf");
            string out69 = Path.Combine(outDir, "批次测试_69×27mm.pdf");
            Assert.True(File.Exists(out45));
            Assert.True(File.Exists(out69));
            Assert.Equal(6, new PdfSplitService().GetSourcePageCount(out45));
            Assert.Equal(1, new PdfSplitService().GetSourcePageCount(out69));
        }

        [UIFact]
        public async Task ConsecutiveMerges_FollowLatestPdfDirectoryAcrossClearAndAppend()
        {
            string dirA = Path.Combine(_tempDir, "BatchA");
            string dirB = Path.Combine(_tempDir, "BatchB");
            string dirC = Path.Combine(_tempDir, "BatchC");
            Directory.CreateDirectory(dirA);
            Directory.CreateDirectory(dirB);
            Directory.CreateDirectory(dirC);

            string pdfA = Path.Combine(dirA, "a1.pdf");
            string pdfB = Path.Combine(dirB, "b1.pdf");
            string pdfC = Path.Combine(dirC, "c1.pdf");
            CreateTestPdf(pdfA, 1, "Batch A");
            CreateTestPdf(pdfB, 2, "Batch B");
            CreateTestPdf(pdfC, 1, "Batch C");

            using var host = new Form { Width = 1120, Height = 720 };
            using var panel = new PdfSplitPanel { Dock = DockStyle.Fill };
            host.Controls.Add(panel);
            host.Show();
            Application.DoEvents();

            var txtOutName = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtMergeOutputName", true)));
            var txtOutDir = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtMergeOutputDir", true)));
            var clearBtn = Assert.Single(panel.Controls.Find("_btnClearMerge", true));
            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);

            // 第 1 批：添加 dirA 下 PDF 并合并 -> 输出到 dirA
            panel.AddMergeFiles(new[] { pdfA });
            Assert.Equal(dirA, txtOutDir.Text);
            txtOutName.Text = "merge_out.pdf";
            await panel.ExecuteMergeAsync();
            Assert.True(File.Exists(Path.Combine(dirA, "merge_out.pdf")));

            // 点击「清空」后再添加 dirB 下 PDF -> 保存目录不能残留 dirA，必须切到 dirB 并输出到 dirB
            onClick.Invoke(clearBtn, new object[] { EventArgs.Empty });
            Assert.Equal(string.Empty, txtOutDir.Text);

            panel.AddMergeFiles(new[] { pdfB });
            Assert.Equal(dirB, txtOutDir.Text);
            await panel.ExecuteMergeAsync();
            Assert.True(File.Exists(Path.Combine(dirB, "merge_out.pdf")));

            // 不清空直接继续拖入 dirC 下 PDF -> 跟随最新 PDF 路径切到 dirC
            panel.AddMergeFiles(new[] { pdfC });
            Assert.Equal(dirC, txtOutDir.Text);
            await panel.ExecuteMergeAsync();
            Assert.True(File.Exists(Path.Combine(dirC, "merge_out.pdf")));
        }

        [Fact]
        public void ReadPageCountAndManifestForPdf_ReadsBothInSinglePassAndFallsBackToLocalStore()
        {
            string src1 = Path.Combine(_tempDir, "s1.pdf");
            string src2 = Path.Combine(_tempDir, "s2.pdf");
            CreateTestPdf(src1, 2, "P1");
            CreateTestPdf(src2, 3, "P2");

            var service = new PdfSplitService();
            var items = new List<PdfMergeFileItem> { service.ReadMergeItemInfo(src1), service.ReadMergeItemInfo(src2) };
            string mergedPath = Path.Combine(_tempDir, "single_pass.pdf");
            string storePath = Path.Combine(_tempDir, "single_pass_store.json");

            var mergeRes = service.MergePdfFiles(items, mergedPath, manifestStorePath: storePath);
            Assert.True(mergeRes.Success);

            var singlePass = PdfMergeManifestHelper.ReadPageCountAndManifestForPdf(mergeRes.OutputPath, storePath);
            Assert.Equal(5, singlePass.PageCount);
            Assert.NotNull(singlePass.Manifest);
            Assert.Equal(2, singlePass.Manifest.Items.Count);
            Assert.Equal("s1.pdf", singlePass.Manifest.Items[0].FileName);
            Assert.Equal("s2.pdf", singlePass.Manifest.Items[1].FileName);
        }

        [UIFact]
        public async Task BtnGoToSplitAfterMerge_SwitchesImmediatelyWithCachedManifestAndSupportsAsyncReload()
        {
            string outDir = Path.Combine(_tempDir, "split_nav_out");
            Directory.CreateDirectory(outDir);
            string pdf1 = Path.Combine(_tempDir, "01_item.pdf");
            string pdf2 = Path.Combine(_tempDir, "02_item.pdf");
            CreateTestPdf(pdf1, 2, "Item1");
            CreateTestPdf(pdf2, 4, "Item2");

            using var host = new Form { Width = 1120, Height = 720 };
            using var panel = new PdfSplitPanel { Dock = DockStyle.Fill };
            host.Controls.Add(panel);
            host.Show();
            Application.DoEvents();

            var txtOutName = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtMergeOutputName", true)));
            var txtOutDir = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtMergeOutputDir", true)));
            var btnGoToSplit = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnGoToSplitAfterMerge", true)));
            var txtSplitPdf = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtPdfPath", true)));
            var lblPageCount = Assert.Single(panel.Controls.Find("_lblSourcePageCount", true));
            var dgvPreview = Assert.IsType<Krypton.Toolkit.KryptonDataGridView>(Assert.Single(panel.Controls.Find("_dgvPreview", true)));

            panel.AddMergeFiles(new[] { pdf1, pdf2 });
            txtOutName.Text = "合批跳转.pdf";
            txtOutDir.Text = outDir;
            await panel.ExecuteMergeAsync();

            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            onClick.Invoke(btnGoToSplit, new object[] { EventArgs.Empty });
            Application.DoEvents();

            string expectedMerged = Path.Combine(outDir, "合批跳转.pdf");
            Assert.True(txtSplitPdf.Visible);
            Assert.Equal(expectedMerged, txtSplitPdf.Text);
            Assert.Equal("共 6 页", lblPageCount.Text);
            Assert.Equal(2, dgvPreview.Rows.Count);
            Assert.Equal("01_item.pdf", dgvPreview.Rows[0].Cells["ColumnOriginalName"].Value?.ToString());
            Assert.Equal("02_item.pdf", dgvPreview.Rows[1].Cells["ColumnOriginalName"].Value?.ToString());

            // 再测试异步从磁盘重读（模拟外部拖入）
            await panel.LoadPdfFileAsync(expectedMerged);
            Assert.Equal("共 6 页", lblPageCount.Text);
            Assert.Equal(2, dgvPreview.Rows.Count);
        }

        [Fact]
        public void ApplyRenameRule_SupportsSequenceBeforeAndAfterOriginalNameWithOuterPrefixAndSuffix()
        {
            var beforeRule = new PdfSplitRenameRule
            {
                Prefix = "1119-",
                Suffix = "_OK",
                SequenceEnabled = true,
                SequencePosition = PdfSplitSequencePosition.BeforeName,
                SequenceStart = 1,
                SequencePadWidth = 3,
                SequenceSeparator = "_"
            };

            Assert.False(new PdfSplitRenameRule { SequenceEnabled = true }.IsEmpty);
            Assert.Equal("1119-001_690 HYS000165 铭牌_OK.pdf",
                PdfMergeManifestHelper.ApplyRenameRule("690 HYS000165 铭牌.pdf", beforeRule, 1));
            Assert.Equal("1119-002_691 YT-052 黑色铭牌_OK.pdf",
                PdfMergeManifestHelper.ApplyRenameRule("691 YT-052 黑色铭牌.pdf", beforeRule, 2));

            var afterRule = new PdfSplitRenameRule
            {
                Prefix = "1119-",
                Suffix = "_OK",
                SequenceEnabled = true,
                SequencePosition = PdfSplitSequencePosition.AfterName,
                SequenceStart = 10,
                SequencePadWidth = 2,
                SequenceSeparator = "-"
            };

            Assert.Equal("1119-690 铭牌-10_OK.pdf",
                PdfMergeManifestHelper.ApplyRenameRule("690 铭牌.pdf", afterRule, 1));
            Assert.Equal("1119-691 铭牌-11_OK.pdf",
                PdfMergeManifestHelper.ApplyRenameRule("691 铭牌.pdf", afterRule, 2));

            var compactRule = new PdfSplitRenameRule
            {
                SequenceEnabled = true,
                SequencePosition = PdfSplitSequencePosition.BeforeName,
                SequenceStart = 0,
                SequencePadWidth = 1,
                SequenceSeparator = string.Empty
            };

            Assert.Equal("0A.pdf", PdfMergeManifestHelper.ApplyRenameRule("A.pdf", compactRule, 1));
            Assert.Equal("1B.pdf", PdfMergeManifestHelper.ApplyRenameRule("B.pdf", compactRule, 2));
        }

        [UIFact]
        public async Task PdfSplitPanel_SequenceToggleAndOptionsUpdatePreviewAndResetCleanly()
        {
            string outDir = Path.Combine(_tempDir, "split_seq_out");
            Directory.CreateDirectory(outDir);
            string pdf1 = Path.Combine(_tempDir, "690 铭牌.pdf");
            string pdf2 = Path.Combine(_tempDir, "691 贴纸.pdf");
            CreateTestPdf(pdf1, 2, "P1");
            CreateTestPdf(pdf2, 3, "P2");

            using var host = new Form { Width = 1120, Height = 720 };
            using var panel = new PdfSplitPanel { Dock = DockStyle.Fill };
            host.Controls.Add(panel);
            host.Show();
            Application.DoEvents();

            var txtOutName = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtMergeOutputName", true)));
            var txtOutDir = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtMergeOutputDir", true)));
            var btnGoToSplit = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnGoToSplitAfterMerge", true)));
            var dgvPreview = Assert.IsType<Krypton.Toolkit.KryptonDataGridView>(Assert.Single(panel.Controls.Find("_dgvPreview", true)));

            var btnToggleSequence = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnToggleSequence", true)));
            var sequenceBar = Assert.Single(panel.Controls.Find("_splitSequenceBar", true));
            var btnSeqPosAfter = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnSeqPosAfter", true)));
            var txtSeqStart = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtSeqStart", true)));
            var btnSeqPad3 = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnSeqPad3", true)));
            var btnSeqSepDash = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnSeqSepDash", true)));
            var lblSeqExample = Assert.Single(panel.Controls.Find("_lblSeqExample", true));
            var txtPrefix = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtPrefix", true)));
            var txtSuffix = Assert.IsType<AntdUI.Input>(Assert.Single(panel.Controls.Find("_txtSuffix", true)));
            var btnPresetOrig = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnPresetOrig", true)));

            panel.AddMergeFiles(new[] { pdf1, pdf2 });
            txtOutName.Text = "序号拆分测试.pdf";
            txtOutDir.Text = outDir;
            await panel.ExecuteMergeAsync();

            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            onClick.Invoke(btnGoToSplit, new object[] { EventArgs.Empty });
            Application.DoEvents();

            Assert.False(sequenceBar.Visible);
            Assert.Equal("690 铭牌.pdf", dgvPreview.Rows[0].Cells["ColumnFileName"].Value?.ToString());

            // 1. 展开加序号，默认 01_原名
            onClick.Invoke(btnToggleSequence, new object[] { EventArgs.Empty });
            Application.DoEvents();
            Assert.True(sequenceBar.Visible);
            Assert.Equal("01_690 铭牌.pdf", dgvPreview.Rows[0].Cells["ColumnFileName"].Value?.ToString());
            Assert.Equal("02_691 贴纸.pdf", dgvPreview.Rows[1].Cells["ColumnFileName"].Value?.ToString());

            // 2. 输入前缀并切到 3 位数：前缀必须在序号前面
            txtPrefix.Text = "1119-";
            onClick.Invoke(btnSeqPad3, new object[] { EventArgs.Empty });
            Application.DoEvents();
            Assert.Equal("1119-001_690 铭牌.pdf", dgvPreview.Rows[0].Cells["ColumnFileName"].Value?.ToString());
            Assert.Equal("1119-002_691 贴纸.pdf", dgvPreview.Rows[1].Cells["ColumnFileName"].Value?.ToString());
            Assert.Contains("1119-001_690 铭牌.pdf", lblSeqExample.Text);

            // 3. 切到原名后(后缀前)、分隔符 '-'、起始 10、后缀 '_OK'
            txtSuffix.Text = "_OK";
            txtSeqStart.Text = "10";
            onClick.Invoke(btnSeqPosAfter, new object[] { EventArgs.Empty });
            onClick.Invoke(btnSeqSepDash, new object[] { EventArgs.Empty });
            Application.DoEvents();
            Assert.Equal("1119-690 铭牌-010_OK.pdf", dgvPreview.Rows[0].Cells["ColumnFileName"].Value?.ToString());
            Assert.Equal("1119-691 贴纸-011_OK.pdf", dgvPreview.Rows[1].Cells["ColumnFileName"].Value?.ToString());

            // 4. 点保留原名后折叠序号并完整还原
            onClick.Invoke(btnPresetOrig, new object[] { EventArgs.Empty });
            Application.DoEvents();
            Assert.False(sequenceBar.Visible);
            Assert.Equal("690 铭牌.pdf", dgvPreview.Rows[0].Cells["ColumnFileName"].Value?.ToString());
            Assert.Equal("691 贴纸.pdf", dgvPreview.Rows[1].Cells["ColumnFileName"].Value?.ToString());
        }

        private static void CreateTestPdfWithMmSize(string path, int pageCount, string textContent, float widthMm, float heightMm)
        {
            float ptPerMm = 72f / 25.4f;
            var size = new PageSize(widthMm * ptPerMm, heightMm * ptPerMm);
            string fontPath = FindChineseFontPath();
            using var writer = new PdfWriter(path);
            using var pdf = new PdfDocument(writer);
            PdfFont font = !string.IsNullOrEmpty(fontPath)
                ? PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.PREFER_EMBEDDED)
                : PdfFontFactory.CreateFont(StandardFonts.HELVETICA);

            for (int i = 0; i < pageCount; i++)
            {
                var page = pdf.AddNewPage(size);
                new PdfCanvas(page).BeginText()
                    .SetFontAndSize(font, 8)
                    .MoveText(10, 20)
                    .ShowText(textContent)
                    .EndText();
            }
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
