using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using OfficeOpenXml;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;
using Path = System.IO.Path;

namespace WindowsFormsApp3.Tests.Services
{
    [Collection("AppSettingsSerial")]
    public sealed class PitStopExcelSerialLookupTests : IDisposable
    {
        private readonly string _tempRoot;
        private readonly PitStopSerialOptions _originalOptions;

        public PitStopExcelSerialLookupTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "PitStopExcelLookupTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            _originalOptions = AppSettings.PitStopSerialOptions.Clone();
        }

        public void Dispose()
        {
            AppSettings.PitStopSerialOptions = _originalOptions;
            try
            {
                if (Directory.Exists(_tempRoot))
                    Directory.Delete(_tempRoot, true);
            }
            catch { }
        }

        [Fact]
        public void LoadWorkbook_ParsesDefaultHeadersSpecSizesAndDeduplicatesReadProgress()
        {
            string xlsx = CreateWorkbook("合并订单.xlsx",
                new[] { "物料编码", "规格型号", "采购数量", "计划跟踪号", "重命名后文件名" },
                new[]
                {
                    new[] { "07.04.001", "MGB专用，97*50MM，亚银过塑", "270", "GEG21012CI2636V1到GEG21012CI2905V1", "004-MGB-589-270pcs.pdf" },
                    new[] { "07.05.001", "EG-720D-2H，24*5mm，白色贴纸", "74", "GEG21122CI0524V1到GEG21122CI0597V1", "014-MGB-590-74pcs" },
                    new[] { "07.07.001", "尺寸:55*40mm，亚银过塑", "74", "", "001-MGB-590-74pcs.pdf" }
                });

            var result = PitStopExcelSerialLookupService.LoadWorkbook(xlsx);
            Assert.True(result.Success, result.ErrorMessage);
            var wb = result.Workbook;
            Assert.Equal(3, wb.TotalStyles);
            Assert.Equal(0, wb.ReadStyleCount);
            Assert.Equal("0/3", wb.ProgressText);
            Assert.Equal("重命名后文件名", wb.MatchedFileNameColumn);
            Assert.Equal("计划跟踪号", wb.MatchedSerialColumn);
            Assert.Equal("规格型号", wb.MatchedSpecColumn);
            Assert.Equal("采购数量", wb.MatchedQuantityColumn);

            // 兼容完整路径和不含 .pdf 后缀匹配
            Assert.True(wb.TryLookup(@"F:\测试\重命名输出\004-MGB-589-270pcs.pdf", out var row1));
            Assert.Equal(2, row1.RowNumber);
            Assert.Equal(new SizeF(97f, 50f), row1.FinishedSize);
            Assert.Equal(270, row1.Quantity);
            Assert.True(wb.RegisterStyleRead(row1));
            Assert.Equal("1/3", wb.ProgressText);

            // 读取同款计数不变
            Assert.False(wb.RegisterStyleRead(row1));
            Assert.Equal("1/3", wb.ProgressText);

            // 不带后缀的表格行也能匹配带 .pdf 的路径
            Assert.True(wb.TryLookup(@"C:\任意路径\014-MGB-590-74pcs.PDF", out var row2));
            Assert.Equal(new SizeF(24f, 5f), row2.FinishedSize);
            Assert.True(wb.RegisterStyleRead(row2));
            Assert.Equal("2/3", wb.ProgressText);

            Assert.True(wb.TryLookup("001-MGB-590-74pcs.pdf", out var row3));
            Assert.Equal(new SizeF(55f, 40f), row3.FinishedSize);
            Assert.True(wb.RegisterStyleRead(row3));
            Assert.Equal("3/3", wb.ProgressText);
            Assert.True(wb.IsAllRead);
        }

        [Fact]
        public void LoadWorkbook_SupportsCustomColumnNamesAndRejectsLegacyXls()
        {
            string xlsx = CreateWorkbook("客户定制表.xlsx",
                new[] { "条码文件", "单号区间", "贴纸大小", "下单数" },
                new[]
                {
                    new[] { "A01.pdf", "ABC0001至ABC0020", "60*20mm", "20" }
                });

            // 默认别名无法识别完全自定义列名
            var defaultRes = PitStopExcelSerialLookupService.LoadWorkbook(xlsx);
            Assert.False(defaultRes.Success);

            // 自定义列名后立即识别
            var customOptions = new PitStopSerialOptions
            {
                ExcelFileNameColumns = "条码文件",
                ExcelSerialRangeColumns = "单号区间",
                ExcelSpecColumns = "贴纸大小",
                ExcelQuantityColumns = "下单数"
            };
            var customRes = PitStopExcelSerialLookupService.LoadWorkbook(xlsx, customOptions);
            Assert.True(customRes.Success, customRes.ErrorMessage);
            Assert.True(customRes.Workbook.TryLookup("A01.pdf", out var row));
            Assert.Equal("ABC0001至ABC0020", row.SerialRangeText);
            Assert.Equal(new SizeF(60f, 20f), row.FinishedSize);
            Assert.Equal(20, row.Quantity);

            // 旧版 .xls 返回清晰中文提示
            string legacyXls = Path.Combine(_tempRoot, "old.xls");
            File.WriteAllText(legacyXls, "dummy");
            var xlsRes = PitStopExcelSerialLookupService.LoadWorkbook(legacyXls);
            Assert.False(xlsRes.Success);
            Assert.Contains(".xlsx", xlsRes.ErrorMessage);
        }

        [UIFact]
        public async Task Presenter_ExcelPriorityAndStyleReadProgress_WorksEndToEnd()
        {
            string pdfDir = Path.Combine(_tempRoot, "pdfs");
            Directory.CreateDirectory(pdfDir);
            string pdf1 = Path.Combine(pdfDir, "004-07.04.002.003.027-MGB-589-270pcs.pdf");
            string pdf2 = Path.Combine(pdfDir, "014-07.05.002.004.007-MGB-590-74pcs.pdf");
            string pdf3 = Path.Combine(pdfDir, "026-年份贴纸.pdf");
            string pdfUnmatched = Path.Combine(pdfDir, "815-旧款带说明.pdf");

            // pdf1 为全转曲无文字 PDF
            WritePdf(pdf1, text: null);
            // pdf2 内含旧流水号说明，但命中 Excel 时必须优先以 Excel 为准
            WritePdf(pdf2, text: "流水号由 OLD0001 到 OLD0005\n成品尺寸: 10*10mm");
            // pdf3 命中 Excel 但「计划跟踪号」为非流水号备注
            WritePdf(pdf3, text: null);
            // pdfUnmatched 不在 Excel 中，应回退 PDF 原文且不增加款数
            WritePdf(pdfUnmatched, text: "流水号由 K0001 到 K0010\n成品尺寸: 60*15mm");

            string xlsx = CreateWorkbook("合并订单.xlsx",
                new[] { "规格型号", "采购数量", "计划跟踪号", "重命名后文件名" },
                new[]
                {
                    new[] { "MGB专用，97*50MM，亚银过塑", "270", "GEG21012CI2636V1到GEG21012CI2905V1", Path.GetFileName(pdf1) },
                    new[] { "EG-720D-2H，24*5mm，白色贴纸", "74", "GEG21122CI0524V1到GEG21122CI0597V1", Path.GetFileName(pdf2) },
                    new[] { "MGB专用，30*7MM，白色贴纸", "2769", "MGB-561/589，内容：Jan 2027", Path.GetFileName(pdf3) }
                });

            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = false;
                o.Variable = "%Page Number%";
            });

            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: o => AppSettings.PitStopSerialOptions = o,
                backupService: new PitStopBackupService(Path.Combine(_tempRoot, "bak"), Path.Combine(_tempRoot, "log")),
                openDroppedFile: _ => { });

            view.Show();
            try
            {
                Assert.False(view.IsExcelStripVisible);
                Assert.False(view.Controls.Find("PitStopExcelStrip", true)[0].Visible);

                // 1. 拖入 Excel 表格 -> 方案 A 绿条出现，显示 0/3
                await presenter.OpenDroppedAsync(xlsx);
                Assert.True(view.IsExcelStripVisible);
                Assert.True(view.Controls.Find("PitStopExcelStrip", true)[0].Visible);
                Assert.Equal("0/3", view.ExcelProgressText);

                bool CanCopyTemplate() => view.Controls.Find("PitStopCopyTemplate", true)[0].Enabled;

                // 2. 读取第 1 款（全转曲无文字）-> 命中 Excel 流水号与尺寸，登记为 1/3
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var outputCounterProp = typeof(PitStopSerialPresenter).GetProperty("OutputCounter", flags);
                var targetSizeField = typeof(PitStopSerialPresenter).GetField("_targetSize", flags);

                Assert.True(await presenter.OpenPathAsync(pdf1, 1));
                Assert.Equal("1/3", view.ExcelProgressText);
                var counter1 = (PitStopSerialCounter)outputCounterProp.GetValue(presenter);
                Assert.NotNull(counter1);
                Assert.Equal("GEG21012CI2636V1", counter1.FirstCode);
                Assert.Equal("GEG21012CI2905V1", counter1.LastCode);
                Assert.Equal(270, counter1.Count);
                Assert.Equal(new SizeF(97f, 50f), (SizeF?)targetSizeField.GetValue(presenter));
                Assert.True(CanCopyTemplate());

                // 3. 重复读取同款 pdf1 -> 款数保持 1/3 不变！
                Assert.True(await presenter.OpenPathAsync(pdf1, 1));
                Assert.Equal("1/3", view.ExcelProgressText);

                // 4. 读取第 2 款（PDF 内有旧号 OLD0001-OLD0005）-> 必须优先采用 Excel 范围与尺寸，登记为 2/3
                Assert.True(await presenter.OpenPathAsync(pdf2, 1));
                Assert.Equal("2/3", view.ExcelProgressText);
                var counter2 = (PitStopSerialCounter)outputCounterProp.GetValue(presenter);
                Assert.NotNull(counter2);
                Assert.Equal("GEG21122CI0524V1", counter2.FirstCode);
                Assert.Equal("GEG21122CI0597V1", counter2.LastCode);
                Assert.Equal(74, counter2.Count);
                Assert.Equal(new SizeF(24f, 5f), (SizeF?)targetSizeField.GetValue(presenter));
                Assert.True(CanCopyTemplate());

                // 5. 读取不在表里的旧款 PDF -> 款数保持 2/3，并回退读取 PDF 原文 K0001..K0010
                Assert.True(await presenter.OpenPathAsync(pdfUnmatched, 1));
                Assert.Null(presenter.CurrentMatchedExcelRow);
                Assert.Equal("2/3", view.ExcelProgressText);
                var counterUnmatched = (PitStopSerialCounter)outputCounterProp.GetValue(presenter);
                Assert.NotNull(counterUnmatched);
                Assert.Equal("K0001", counterUnmatched.FirstCode);
                Assert.Equal("K0010", counterUnmatched.LastCode);
                Assert.True(CanCopyTemplate());

                // 6. 读取第 3 款（命中表但无流水号备注）-> 款数登记完成 3/3 (✓ 3/3)，不启用复制模板
                Assert.True(await presenter.OpenPathAsync(pdf3, 1));
                Assert.Equal("✓ 3/3", view.ExcelProgressText);
                Assert.False(CanCopyTemplate());

                // 7. 重置已读款数 -> 回到 0/3；卸载表格 -> 绿条隐藏
                presenter.ResetExcelReadProgress();
                Assert.Equal("0/3", view.ExcelProgressText);
                presenter.ClearExcelTable();
                Assert.False(view.IsExcelStripVisible);
                Assert.False(view.Controls.Find("PitStopExcelStrip", true)[0].Visible);
            }
            finally
            {
                view.Hide();
            }
        }

        [Fact]
        public void FindCanvasPlaceholderCode_LocatesShiftedBatchCodeAndRejectsAmbiguousTie()
        {
            var serial = PitStopSerialParserService.ParseSerial("GEG21012CI2636V1到GEG21012CI2905V1", 4, false, 270);
            Assert.NotNull(serial.Selected);

            // 同一旧占位码出现 2 处（如铭牌上下各 1 处）不视为歧义，稳定返回该旧占位码
            var lines = new[]
            {
                new PitStopPdfTextLine("GEG21012BI8676V1", new RectangleF(0.4f, 0.2f, 0.1f, 0.01f)),
                new PitStopPdfTextLine("GEG21012BI8676V1", new RectangleF(0.4f, 0.5f, 0.1f, 0.01f)),
                new PitStopPdfTextLine("需要更换的是流水号（S/N.），字体Arial 6.5PT，亚银过塑", new RectangleF(0.2f, 0.6f, 0.6f, 0.01f))
            };
            string found = PitStopSerialParserService.FindCanvasPlaceholderCode(lines, serial, RectangleF.Empty, RectangleF.Empty);
            Assert.Equal("GEG21012BI8676V1", found);

            // 带 S/N.: 前缀的旧占位码也能精准定位
            var serial2 = PitStopSerialParserService.ParseSerial("GEG21122CI0524V1到GEG21122CI0597V1", 4, false, 74);
            var linesWithPrefix = new[]
            {
                new PitStopPdfTextLine("S/N.:GEG21122BI5296V1", new RectangleF(0.1f, 0.05f, 0.2f, 0.01f)),
                new PitStopPdfTextLine("彩箱流水号贴纸，尺寸：24*5mm", new RectangleF(0.1f, 0.1f, 0.4f, 0.01f))
            };
            string found2 = PitStopSerialParserService.FindCanvasPlaceholderCode(linesWithPrefix, serial2, RectangleF.Empty, RectangleF.Empty);
            Assert.Equal("GEG21122BI5296V1", found2);

            // 无关型号/电压绝不误配
            var unrelated = new[]
            {
                new PitStopPdfTextLine("EG-550-1H 220-240V 50Hz", new RectangleF(0.1f, 0.2f, 0.4f, 0.01f))
            };
            Assert.Null(PitStopSerialParserService.FindCanvasPlaceholderCode(unrelated, serial, RectangleF.Empty, RectangleF.Empty));

            // 出现两个「不同内容」的同分候选码时安全返回 null，避免误标
            var tied = new[]
            {
                new PitStopPdfTextLine("GEG21012AI0001V1", new RectangleF(0.1f, 0.2f, 0.2f, 0.01f)),
                new PitStopPdfTextLine("GEG21012BI0002V1", new RectangleF(0.1f, 0.4f, 0.2f, 0.01f))
            };
            Assert.Null(PitStopSerialParserService.FindCanvasPlaceholderCode(tied, serial, RectangleF.Empty, RectangleF.Empty));
        }

        [UIFact]
        public async Task Presenter_ExcelMode_AutoRecolorsMismatchedPlaceholderCodeBothOccurrencesToPitStopSpot()
        {
            string pdfDir = Path.Combine(_tempRoot, "recolor_pdfs");
            Directory.CreateDirectory(pdfDir);
            string pdfPath = Path.Combine(pdfDir, "004-07.04.002.003.027-MGB-589-270pcs.pdf");
            WritePdf(pdfPath, text: "GEG21012BI8676V1\nGEG21012BI8676V1");
            byte[] originalBytes = File.ReadAllBytes(pdfPath);

            string xlsx = CreateWorkbook("合并订单_标色.xlsx",
                new[] { "规格型号", "采购数量", "计划跟踪号", "重命名后文件名" },
                new[]
                {
                    new[] { "MGB专用，97*50MM，亚银过塑", "270", "GEG21012CI2636V1到GEG21012CI2905V1", Path.GetFileName(pdfPath) }
                });

            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = true;
                o.IncludeDetectedPrefix = false;
                o.Variable = "%Page Number%";
            });

            string openedPath = null;
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: o => AppSettings.PitStopSerialOptions = o,
                backupService: new PitStopBackupService(Path.Combine(_tempRoot, "bak_rc"), Path.Combine(_tempRoot, "log_rc")),
                openDroppedFile: p => openedPath = p);

            await presenter.OpenDroppedAsync(xlsx);
            await presenter.OpenDroppedAsync(pdfPath);

            // 1. 原目录文件丝毫未动，且已生成并打开标色工作副本
            Assert.Equal(originalBytes, File.ReadAllBytes(pdfPath));
            Assert.NotNull(openedPath);
            Assert.NotEqual(pdfPath, openedPath);
            Assert.True(File.Exists(openedPath));

            // 2. 验证标色结果已成功标记专色 PitStop（且两处旧占位码全部命中）
            var recolorCheck = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "GEG21012CI2636V1", "", RectangleF.Empty, RectangleF.Empty,
                outputPath: Path.Combine(_tempRoot, "verify_recolor.pdf"),
                fallbackCanvasCode: "GEG21012BI8676V1");
            Assert.Equal(PitStopFirstCodeColorStatus.Success, recolorCheck.Status);
            Assert.Equal(2, recolorCheck.MatchedCount);
            Assert.Equal("GEG21012BI8676V1", recolorCheck.MatchedText);

            // 3. 验证「填变量」能带出旧占位码的真实字号与字体（不能被 VerifiedProductSerialStyle 误滤掉）
            var preflightValues = presenter.BuildSmartPreflightValues();
            Assert.NotNull(preflightValues);
            Assert.Equal("11", preflightValues.FontSizePt);
            Assert.Equal("97", preflightValues.FinishedWidthMm);
            Assert.Equal("50", preflightValues.FinishedHeightMm);
        }

        [UIFact]
        public async Task SkipVerifyPrefixToggle_AllowsPureSerialCodesWithoutPrefixToPassVerification()
        {
            string pdfDir = Path.Combine(_tempRoot, "skip_pfx_src");
            string monDir = Path.Combine(_tempRoot, "skip_pfx_mon");
            Directory.CreateDirectory(pdfDir);
            Directory.CreateDirectory(monDir);

            string pdfPath = Path.Combine(pdfDir, "014-07.05.002.004.007-MGB-590-3pcs.pdf");
            // 原稿正文带 S/N.: 前缀
            WritePdf(pdfPath, text: "S/N.:GEG21122BI5296V1");

            string xlsx = CreateWorkbook("免查前缀测试.xlsx",
                new[] { "规格型号", "采购数量", "计划跟踪号", "重命名后文件名" },
                new[]
                {
                    new[] { "EG-720D-2H，24*5mm，白色贴纸", "3", "GEG21122CI0524V1到GEG21122CI0526V1", Path.GetFileName(pdfPath) }
                });

            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = false;
                o.IncludeDetectedPrefix = false;
                o.SkipVerifySerialPrefix = false;
                o.SendToMonitorCopy = true;
                o.Variable = "%Page Number%";
            });

            // 模拟成品 PDF：3 页、24×5mm，仅印纯流水号（无 S/N.: 前缀）
            string finishedPurePdf = Path.Combine(_tempRoot, "finished_pure_3p.pdf");
            WriteMultiPagePdf(finishedPurePdf, 24f, 5f, new[] { "GEG21122CI0524V1", "GEG21122CI0525V1", "GEG21122CI0526V1" });

            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: o => AppSettings.PitStopSerialOptions = o,
                backupService: new PitStopBackupService(Path.Combine(_tempRoot, "bak_sp"), Path.Combine(_tempRoot, "log_sp")),
                openDroppedFile: _ => { },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                getMonitorDirectory: () => monDir,
                showFinishedSizeAlert: (_, _, _, _, _) => (false, null, null),
                saveCopyInAcrobat: (_, dst) =>
                {
                    File.Copy(finishedPurePdf, dst, overwrite: true);
                    return new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                });

            view.Show();
            try
            {
                await presenter.OpenDroppedAsync(xlsx);
                Assert.True(await presenter.OpenPathAsync(pdfPath, 1));

                var skipControl = Assert.Single(view.Controls.Find("PitStopSkipVerifyPrefix", true));
                Assert.True(skipControl.Visible);
                Assert.Equal("查前缀", skipControl.Text);
                Assert.False(view.IsSkipVerifyPrefixActive);

                // 1. 默认关闭「免查前缀」时：成品缺少 S/N.: 前缀 -> 核对拦截不送出
                bool sentWithoutSkip = await presenter.SendToMonitorAsync();
                Assert.False(sentWithoutSkip);
                Assert.False(File.Exists(Path.Combine(monDir, Path.GetFileName(pdfPath))));

                // 2. 点击「免查前缀」开关 -> 变为“免查前缀”，再送出直接放行！
                var onClick = typeof(System.Windows.Forms.Control).GetMethod("OnClick",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                onClick.Invoke(skipControl, new object[] { EventArgs.Empty });
                Assert.True(view.IsSkipVerifyPrefixActive);
                Assert.Equal("免查前缀", skipControl.Text);
                Assert.True(AppSettings.PitStopSerialOptions.SkipVerifySerialPrefix);

                bool sentWithSkip = await presenter.SendToMonitorAsync();
                Assert.True(sentWithSkip);
                Assert.True(File.Exists(Path.Combine(monDir, Path.GetFileName(pdfPath))));
            }
            finally
            {
                view.Hide();
            }
        }

        private static void WriteMultiPagePdf(string path, float widthMm, float heightMm, string[] pageTexts)
        {
            float w = widthMm * 72f / 25.4f;
            float h = heightMm * 72f / 25.4f;
            using var pdf = new PdfDocument(new PdfWriter(path));
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            foreach (string text in pageTexts)
            {
                var page = pdf.AddNewPage(new iText.Kernel.Geom.PageSize(w, h));
                page.SetTrimBox(new iText.Kernel.Geom.Rectangle(0, 0, w, h));
                new PdfCanvas(page).BeginText().SetFontAndSize(font, 6).MoveText(4, 4).ShowText(text).EndText();
            }
        }

        [Fact]
        public void SyncReadMarksToFile_WritesExcelColumnRestoresAcrossReopenAndHandlesExcelLock()
        {
            string xlsx = CreateWorkbook("持久化进度表.xlsx",
                new[] { "规格型号", "采购数量", "计划跟踪号", "重命名后文件名" },
                new[]
                {
                    new[] { "MGB专用，97*50MM", "270", "GEG21012CI2636V1到GEG21012CI2905V1", "004-A.pdf" },
                    new[] { "EG-720D-2H，24*5mm", "74", "GEG21122CI0524V1到GEG21122CI0597V1", "014-B.pdf" },
                    new[] { "MGB专用，30*7MM", "100", "", "026-C.pdf" }
                });

            // 1. 首次载入无标记列 -> 0/3，登记前 2 款并写回表格
            var wb1 = PitStopExcelSerialLookupService.LoadWorkbook(xlsx).Workbook;
            Assert.Equal("0/3", wb1.ProgressText);
            Assert.True(wb1.TryLookup("004-A.pdf", out var r1));
            Assert.True(wb1.TryLookup("014-B.pdf", out var r2));
            Assert.True(wb1.RegisterStyleRead(r1));
            Assert.True(wb1.RegisterStyleRead(r2));
            var sync1 = PitStopExcelSerialLookupService.SyncReadMarksToFile(wb1);
            Assert.True(sync1.Success, sync1.ErrorMessage);
            Assert.False(wb1.HasPendingDiskSync);
            Assert.Equal("流水号进度", wb1.MatchedMarkColumn);

            // 2. 模拟软件重启重新载入同一张表 -> 自动从「流水号进度」列恢复为 2/3，原列丝毫未损
            var wb2 = PitStopExcelSerialLookupService.LoadWorkbook(xlsx).Workbook;
            Assert.Equal(2, wb2.InitialRestoredReadCount);
            Assert.Equal("2/3", wb2.ProgressText);
            Assert.True(wb2.TryLookup("004-A.pdf", out var r1Again));
            Assert.Equal("GEG21012CI2636V1到GEG21012CI2905V1", r1Again.SerialRangeText);
            Assert.False(wb2.RegisterStyleRead(r1Again)); // 同款重复读不累加
            Assert.Equal("2/3", wb2.ProgressText);

            // 3. 模拟表格正被 Excel 独占打开 -> 写回安全失败并标 HasPendingDiskSync，绝不抛异常或损坏文件
            Assert.True(wb2.TryLookup("026-C.pdf", out var r3));
            Assert.True(wb2.RegisterStyleRead(r3));
            Assert.Equal("3/3", wb2.ProgressText);
            using (var excelLock = new FileStream(xlsx, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                var lockedSync = PitStopExcelSerialLookupService.SyncReadMarksToFile(wb2);
                Assert.False(lockedSync.Success);
                Assert.True(wb2.HasPendingDiskSync);
            }

            // 4. 关闭 Excel 释放锁后再次同步 -> 一次性补齐 3/3，重开即恢复 3/3
            var catchupSync = PitStopExcelSerialLookupService.SyncReadMarksToFile(wb2);
            Assert.True(catchupSync.Success, catchupSync.ErrorMessage);
            Assert.False(wb2.HasPendingDiskSync);

            var wb3 = PitStopExcelSerialLookupService.LoadWorkbook(xlsx).Workbook;
            Assert.Equal("3/3", wb3.ProgressText);
            Assert.True(wb3.IsAllRead);

            // 5. 重置进度并同步 -> 表格内标记被清空，再重开为 0/3
            wb3.ResetReadProgress();
            Assert.True(PitStopExcelSerialLookupService.SyncReadMarksToFile(wb3).Success);
            var wb4 = PitStopExcelSerialLookupService.LoadWorkbook(xlsx).Workbook;
            Assert.Equal("0/3", wb4.ProgressText);
        }

        [UIFact]
        public async Task Presenter_PersistsExcelProgressAcrossAppRestartAndClearsOnReset()
        {
            string pdfDir = Path.Combine(_tempRoot, "persist_pdfs");
            Directory.CreateDirectory(pdfDir);
            string pdf1 = Path.Combine(pdfDir, "004-persist-1.pdf");
            string pdf2 = Path.Combine(pdfDir, "014-persist-2.pdf");
            WritePdf(pdf1, text: null);
            WritePdf(pdf2, text: null);

            string xlsx = CreateWorkbook("重启恢复进度.xlsx",
                new[] { "规格型号", "采购数量", "计划跟踪号", "重命名后文件名" },
                new[]
                {
                    new[] { "MGB专用，97*50MM", "270", "GEG21012CI2636V1到GEG21012CI2905V1", Path.GetFileName(pdf1) },
                    new[] { "EG-720D-2H，24*5mm", "74", "GEG21122CI0524V1到GEG21122CI0597V1", Path.GetFileName(pdf2) }
                });

            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = false;
                o.Variable = "%Page Number%";
            });

            // 会话 1：拖入表格并读取第 1 款 -> 自动写回 Excel（1/2）
            using (var view1 = new PitStopSerialFloatingForm())
            using (var presenter1 = new PitStopSerialPresenter(
                view1,
                saveOptions: o => AppSettings.PitStopSerialOptions = o,
                backupService: new PitStopBackupService(Path.Combine(_tempRoot, "bak_p1"), Path.Combine(_tempRoot, "log_p1")),
                openDroppedFile: _ => { }))
            {
                await presenter1.OpenDroppedAsync(xlsx);
                Assert.Equal("0/2", view1.ExcelProgressText);
                Assert.True(await presenter1.OpenPathAsync(pdf1, 1));
                Assert.Equal("1/2", view1.ExcelProgressText);
            }

            // 会话 2（模拟软件关闭再打开）：重新拖入同一张 Excel -> 立即恢复为 1/2！
            using (var view2 = new PitStopSerialFloatingForm())
            using (var presenter2 = new PitStopSerialPresenter(
                view2,
                saveOptions: o => AppSettings.PitStopSerialOptions = o,
                backupService: new PitStopBackupService(Path.Combine(_tempRoot, "bak_p2"), Path.Combine(_tempRoot, "log_p2")),
                openDroppedFile: _ => { }))
            {
                await presenter2.OpenDroppedAsync(xlsx);
                Assert.Equal("1/2", view2.ExcelProgressText);

                // 重读第 1 款不变，读第 2 款完成 ✓ 2/2
                Assert.True(await presenter2.OpenPathAsync(pdf1, 1));
                Assert.Equal("1/2", view2.ExcelProgressText);
                Assert.True(await presenter2.OpenPathAsync(pdf2, 1));
                Assert.Equal("✓ 2/2", view2.ExcelProgressText);

                // 重置进度并清空表格标记
                presenter2.ResetExcelReadProgress();
                Assert.Equal("0/2", view2.ExcelProgressText);
            }

            // 会话 3：再次载入确认表格标记已被清空为 0/2
            var finalWb = PitStopExcelSerialLookupService.LoadWorkbook(xlsx).Workbook;
            Assert.Equal("0/2", finalWb.ProgressText);
        }

        [UIFact]
        public void SettingsForm_RoundTripsCustomExcelColumnOptions()
        {
            var initial = new PitStopSerialOptions
            {
                TailWidth = 4,
                ExcelFileNameColumns = "重命名后文件名,自定义文件列",
                ExcelSerialRangeColumns = "计划跟踪号,号段列",
                ExcelSpecColumns = "规格型号",
                ExcelQuantityColumns = "采购数量"
            };

            using var form = new PitStopSerialSettingsForm(initial);
            var read = form.ReadOptions(initial);
            Assert.Equal("重命名后文件名,自定义文件列", read.ExcelFileNameColumns);
            Assert.Equal("计划跟踪号,号段列", read.ExcelSerialRangeColumns);
            Assert.Equal("规格型号", read.ExcelSpecColumns);
            Assert.Equal("采购数量", read.ExcelQuantityColumns);
        }

        private string CreateWorkbook(string fileName, string[] headers, string[][] rows)
        {
            string path = Path.Combine(_tempRoot, fileName);
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage();
            var ws = pkg.Workbook.Worksheets.Add("Sheet1");
            for (int c = 0; c < headers.Length; c++)
                ws.Cells[1, c + 1].Value = headers[c];
            for (int r = 0; r < rows.Length; r++)
            {
                for (int c = 0; c < rows[r].Length; c++)
                    ws.Cells[r + 2, c + 1].Value = rows[r][c];
            }
            pkg.SaveAs(new FileInfo(path));
            return path;
        }

        private static void WritePdf(string path, string text)
        {
            using var pdf = new PdfDocument(new PdfWriter(path));
            var page = pdf.AddNewPage(iText.Kernel.Geom.PageSize.A4);
            if (!string.IsNullOrEmpty(text))
            {
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var canvas = new PdfCanvas(page);
                float y = 760f;
                foreach (string line in text.Split('\n'))
                {
                    // Helvetica 仅支持 ASCII，测试用数字和英文段
                    string asciiLine = line.Replace("流水号由", "S/N:").Replace("到", " - ").Replace("成品尺寸:", "SIZE:");
                    canvas.BeginText().SetFontAndSize(font, 11).MoveText(40, y).ShowText(asciiLine).EndText();
                    y -= 18f;
                }
            }
        }
    }
}
