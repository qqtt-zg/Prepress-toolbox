using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using iText.IO.Font;
using iText.IO.Font.Constants;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Colorspace;
using iText.Kernel.Pdf.Xobject;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;
using Color = iText.Kernel.Colors.Color;
using PageSize = iText.Kernel.Geom.PageSize;
using Path = System.IO.Path;
using PdfRectangle = iText.Kernel.Geom.Rectangle;

namespace WindowsFormsApp3.Tests.Services
{
    [Collection("AppSettingsSerial")]
    public sealed class PitStopFirstCodeColorServiceTests : IDisposable
    {
        private static readonly string[] DefaultAnchors = { "更改内容", "修改内容", "铭牌尺寸", "流水号由" };
        private readonly string _tempDir;
        private readonly bool _origAutoTag;
        private readonly bool _origIncludePrefix;

        public PitStopFirstCodeColorServiceTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "PitStopFirstCodeColorTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _origAutoTag = AppSettings.PitStopSerialOptions.AutoTagFirstCodeColor;
            _origIncludePrefix = AppSettings.PitStopSerialOptions.IncludeDetectedPrefix;
        }

        public void Dispose()
        {
            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = _origAutoTag;
                o.IncludeDetectedPrefix = _origIncludePrefix;
            });
            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, true);
            }
            catch { }
        }

        [Fact]
        public void RecolorFirstCode_PrefixOff_OnlyColorsCodeAndPreservesPrefixAndNoteArea()
        {
            string pdfPath = Path.Combine(_tempDir, "single_tj_prefix_off.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "流水号由 S/N: A0001 - A0500");

            var result = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "A0001", activePrefix: "", RectangleF.Empty, RectangleF.Empty, DefaultAnchors);

            Assert.True(result.Status == PitStopFirstCodeColorStatus.Success, result.Message);
            Assert.False(result.IncludedPrefix);
            Assert.Equal("A0001", result.MatchedText);
            Assert.Equal(1, result.MatchedCount);

            var runs = InspectTextColors(pdfPath, 1);
            // 正文区：S/N: 保持黑色，A0001 变为 C0 M88 Y0 K0
            var productRuns = runs.Where(r => r.TopY > 200).ToList();
            Assert.Contains(productRuns, r => r.Text.Contains("S/N:") && !r.IsTargetM88);
            Assert.Contains(productRuns, r => r.Text.Trim() == "A0001" && r.IsTargetM88);

            // 说明区：绝不误改
            var noteRuns = runs.Where(r => r.TopY <= 200).ToList();
            Assert.NotEmpty(noteRuns);
            Assert.All(noteRuns, r => Assert.False(r.IsTargetM88));
        }

        [Fact]
        public void RecolorFirstCode_PrefixOn_ColorsWholePrefixAndCodeInProductAreaOnly()
        {
            string pdfPath = Path.Combine(_tempDir, "single_tj_prefix_on.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "流水号由 S/N: A0001 - A0500");

            var result = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "A0001", activePrefix: "S/N: ", RectangleF.Empty, RectangleF.Empty, DefaultAnchors);

            Assert.True(result.Status == PitStopFirstCodeColorStatus.Success, result.Message);
            Assert.True(result.IncludedPrefix);
            Assert.Equal("S/N: A0001", result.MatchedText);

            var runs = InspectTextColors(pdfPath, 1);
            var productM88 = string.Concat(runs.Where(r => r.TopY > 200 && r.IsTargetM88).Select(r => r.Text)).Trim();
            Assert.Equal("S/N: A0001", productM88);

            // 正文区其它文字（如标题）应保持原色
            Assert.Contains(runs, r => r.TopY > 200 && r.Text.Contains("MODEL") && !r.IsTargetM88);
            // 说明区保持原色
            Assert.All(runs.Where(r => r.TopY <= 200), r => Assert.False(r.IsTargetM88));
        }

        [Fact]
        public void RecolorFirstCode_TjArrayWithKerning_SplitsCodeCleanlyWhenPrefixOff()
        {
            string pdfPath = Path.Combine(_tempDir, "tj_array_kerning.pdf");
            using (var writer = new PdfWriter(pdfPath))
            using (var pdf = new PdfDocument(writer))
            {
                var page = pdf.AddNewPage(new PageSize(520, 400));
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
                var canvas = new PdfCanvas(page);
                canvas.SetFillColor(ColorConstants.BLACK);
                canvas.BeginText();
                canvas.SetFontAndSize(font, 12);
                canvas.MoveText(40, 320);
                // 写入包含 kerning 调整值的原始 TJ 数组
                canvas.WriteLiteral("[(S/N: ) -35 (A00) 20 (01) -10 ( TAIL)] TJ\n");
                canvas.EndText();
            }

            var result = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "A0001", activePrefix: "", RectangleF.Empty, RectangleF.Empty, DefaultAnchors);

            Assert.True(result.Status == PitStopFirstCodeColorStatus.Success, result.Message);

            var runs = InspectTextColors(pdfPath, 1);
            string m88Text = string.Concat(runs.Where(r => r.IsTargetM88).Select(r => r.Text)).Trim();
            string nonM88Text = string.Concat(runs.Where(r => !r.IsTargetM88).Select(r => r.Text));

            Assert.Equal("A0001", m88Text);
            Assert.Contains("S/N:", nonM88Text);
            Assert.Contains("TAIL", nonM88Text);
        }

        [Fact]
        public void RecolorFirstCode_SplitPrefixAndCodeFragments_RespectsPrefixSwitch()
        {
            string pdfPath = Path.Combine(_tempDir, "split_fragments.pdf");
            using (var writer = new PdfWriter(pdfPath))
            using (var pdf = new PdfDocument(writer))
            {
                var page = pdf.AddNewPage(new PageSize(520, 400));
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var canvas = new PdfCanvas(page);
                canvas.SetFillColor(ColorConstants.BLACK);
                canvas.BeginText();
                canvas.SetFontAndSize(font, 12);
                canvas.SetTextMatrix(40, 320);
                canvas.ShowText("S/N:");
                canvas.SetTextMatrix(85, 320);
                canvas.ShowText("A0001");
                canvas.EndText();
            }

            // 开启前缀：两段独立片段都变 M88
            var result = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "A0001", activePrefix: "S/N: ", RectangleF.Empty, RectangleF.Empty, DefaultAnchors);

            Assert.True(result.Status == PitStopFirstCodeColorStatus.Success, result.Message);
            Assert.True(result.IncludedPrefix);

            var runs = InspectTextColors(pdfPath, 1);
            Assert.Contains(runs, r => r.Text.Trim() == "S/N:" && r.IsTargetM88);
            Assert.Contains(runs, r => r.Text.Trim() == "A0001" && r.IsTargetM88);
        }

        [Fact]
        public void RecolorFirstCode_EmbeddedCidIdentityHFont_SplitsWithoutGarbledGlyphs()
        {
            string fontPath = FindAvailableTrueTypeFont();
            if (fontPath == null)
                return;

            string pdfPath = Path.Combine(_tempDir, "cid_identity_h.pdf");
            using (var writer = new PdfWriter(pdfPath))
            using (var pdf = new PdfDocument(writer))
            {
                var page = pdf.AddNewPage(new PageSize(520, 400));
                var font = PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H,
                    PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED);
                var canvas = new PdfCanvas(page);
                canvas.SetFillColor(ColorConstants.BLACK);
                canvas.BeginText();
                canvas.SetFontAndSize(font, 12);
                canvas.SetTextMatrix(40, 320);
                canvas.ShowText("S/N: B1001");
                canvas.SetTextMatrix(40, 80);
                canvas.ShowText("更改内容：S/N: B1001 - B1200");
                canvas.EndText();
            }

            // 关闭前缀：CID 字体下拆分 S/N: 与 B1001，不应乱码
            var result = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "B1001", activePrefix: "", RectangleF.Empty, RectangleF.Empty, DefaultAnchors);

            Assert.True(result.Status == PitStopFirstCodeColorStatus.Success, result.Message);

            var runs = InspectTextColors(pdfPath, 1);
            var productRuns = runs.Where(r => r.TopY > 200).ToList();
            string productFull = string.Concat(productRuns.Select(r => r.Text)).Trim();
            Assert.Equal("S/N: B1001", productFull);
            Assert.Contains(productRuns, r => r.Text.Contains("S/N:") && !r.IsTargetM88);
            Assert.Contains(productRuns, r => r.Text.Trim() == "B1001" && r.IsTargetM88);
            Assert.All(runs.Where(r => r.TopY <= 200), r => Assert.False(r.IsTargetM88));
        }

        [Fact]
        public void RecolorFirstCode_SharedFormXObject_ClonesSoOnlyProductInstanceChanges()
        {
            string pdfPath = Path.Combine(_tempDir, "shared_form.pdf");
            string fontPath = FindAvailableTrueTypeFont();
            using (var writer = new PdfWriter(pdfPath))
            using (var pdf = new PdfDocument(writer))
            {
                var page = pdf.AddNewPage(new PageSize(520, 400));
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
                var noteFont = fontPath != null
                    ? PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED)
                    : font;

                // 创建一个共享 Form XObject，在正文区和说明区各画一次
                var form = new PdfFormXObject(new PdfRectangle(0, 0, 140, 30));
                var formCanvas = new PdfCanvas(form, pdf);
                formCanvas.SetFillColor(ColorConstants.BLACK);
                formCanvas.BeginText();
                formCanvas.SetFontAndSize(font, 12);
                formCanvas.SetTextMatrix(0, 8);
                formCanvas.ShowText("S/N: C0001");
                formCanvas.EndText();

                var pageCanvas = new PdfCanvas(page);
                // 上方正文区引用
                pageCanvas.AddXObjectAt(form, 40, 320);

                // 下方说明区锚点 + 同一 Form 引用
                pageCanvas.SetFillColor(ColorConstants.BLACK);
                pageCanvas.BeginText();
                pageCanvas.SetFontAndSize(noteFont, 10);
                pageCanvas.SetTextMatrix(40, 120);
                pageCanvas.ShowText(fontPath != null ? "更改内容" : "NOTE");
                pageCanvas.EndText();
                pageCanvas.AddXObjectAt(form, 40, 80);
            }

            // 若无中文字体则通过手工正文区限定上半区
            var body = fontPath != null ? RectangleF.Empty : new RectangleF(0f, 0f, 1f, 0.5f);
            var result = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "C0001", activePrefix: "", body, RectangleF.Empty, DefaultAnchors);

            Assert.True(result.Status == PitStopFirstCodeColorStatus.Success, result.Message);

            var runs = InspectTextColors(pdfPath, 1);
            // 上方正文区 C0001 变为 M88
            Assert.Contains(runs, r => r.TopY > 250 && r.Text.Trim() == "C0001" && r.IsTargetM88);
            // 下方说明区同一个 Form 仍保持原黑色
            Assert.All(runs.Where(r => r.TopY < 150), r => Assert.False(r.IsTargetM88));
        }

        [Fact]
        public void RecolorFirstCode_OutlinedPdfWithoutText_LeavesOriginalBytesUntouched()
        {
            string pdfPath = Path.Combine(_tempDir, "outlined.pdf");
            using (var writer = new PdfWriter(pdfPath))
            using (var pdf = new PdfDocument(writer))
            {
                var page = pdf.AddNewPage(new PageSize(200, 200));
                var canvas = new PdfCanvas(page);
                canvas.SetFillColor(ColorConstants.BLACK);
                canvas.Rectangle(20, 20, 100, 40);
                canvas.Fill();
            }

            byte[] beforeBytes = File.ReadAllBytes(pdfPath);
            var result = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "A0001", activePrefix: "", RectangleF.Empty, RectangleF.Empty, DefaultAnchors);

            Assert.Equal(PitStopFirstCodeColorStatus.NotFoundInProductArea, result.Status);
            Assert.Equal(beforeBytes, File.ReadAllBytes(pdfPath));
        }

        [Fact]
        public async Task Presenter_PlanC_OpensTaggedWorkingCopyInBackupDir_ProtectsOriginal_AndRetagsCleanly()
        {
            string sourceDir = Path.Combine(_tempDir, "source_protect");
            string backupDir = Path.Combine(_tempDir, "backup_protect");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "dropped_A0001-A0010.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0010");
            byte[] originalBytes = File.ReadAllBytes(pdfPath);

            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = true;
                o.IncludeDetectedPrefix = true;
            });

            string openedPath = null;
            bool openedFileWasColored = false;

            using var view = new PitStopSerialFloatingForm();
            var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_protect"));
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: _ => { },
                backupService: backupSvc,
                openDroppedFile: p =>
                {
                    openedPath = p;
                    var runs = InspectTextColors(p, 1);
                    openedFileWasColored = runs.Any(r => r.TopY > 200 && r.IsTargetM88);
                },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = false },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = false }));

            // 1. 拖入 PDF：在备份区生成同名标色工作副本并打开，原目录原始文件一字节不动！
            await presenter.OpenDroppedAsync(pdfPath);

            Assert.NotNull(openedPath);
            Assert.NotEqual(pdfPath, openedPath);
            Assert.StartsWith(backupDir, openedPath, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(Path.GetFileName(pdfPath), Path.GetFileName(openedPath));
            Assert.True(openedFileWasColored);
            Assert.True(File.Exists(presenter.CurrentBackupPath));
            Assert.Equal(originalBytes, File.ReadAllBytes(pdfPath)); // 原目录文件保持未标色原稿！

            var afterDropRuns = InspectTextColors(openedPath, 1);
            Assert.Equal("S/N: A0001",
                string.Concat(afterDropRuns.Where(r => r.TopY > 200 && r.IsTargetM88).Select(r => r.Text)).Trim());

            // 2. 模拟用户关闭前缀开关，再点「重标」：基于原稿备份干净重标，原目录依旧纹丝不动
            var togglePrefixCmd = typeof(PitStopSerialPresenter).GetMethod("ToggleSerialPrefix",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            togglePrefixCmd.Invoke(presenter, null);

            bool retagged = await presenter.RecolorFirstCodeAsync(isAuto: false, reopenInAcrobatIfWasOpen: false);
            Assert.True(retagged);

            var afterRetagRuns = InspectTextColors(openedPath, 1);
            var productRuns = afterRetagRuns.Where(r => r.TopY > 200).ToList();
            Assert.Contains(productRuns, r => r.Text.Contains("S/N:") && !r.IsTargetM88);
            Assert.Contains(productRuns, r => r.Text.Trim() == "A0001" && r.IsTargetM88);
            Assert.All(afterRetagRuns.Where(r => r.TopY <= 200), r => Assert.False(r.IsTargetM88));
            Assert.Equal(originalBytes, File.ReadAllBytes(pdfPath));
        }

        [Fact]
        public async Task Presenter_WorkingCopyManualSave_ImmediatelySyncsAndReplacesOriginalFile()
        {
            string sourceDir = Path.Combine(_tempDir, "source_sync");
            string backupDir = Path.Combine(_tempDir, "backup_sync");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "manual_save_A0001.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0005");
            byte[] originalBytes = File.ReadAllBytes(pdfPath);

            bool origCopyMode = AppSettings.PitStopSerialOptions.SendToMonitorCopy;
            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = true;
                o.IncludeDetectedPrefix = false;
                o.SendToMonitorCopy = false;
            });

            try
            {
                string openedWorkPath = null;
                using var view = new PitStopSerialFloatingForm();
                var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_sync"));
                using var presenter = new PitStopSerialPresenter(
                    view,
                    saveOptions: _ => { },
                    backupService: backupSvc,
                    openDroppedFile: p => openedWorkPath = p,
                    saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = false },
                    closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = false }));

                await presenter.OpenDroppedAsync(pdfPath);
                Assert.NotNull(openedWorkPath);
                Assert.Equal(originalBytes, File.ReadAllBytes(pdfPath)); // 未按 Ctrl+S 保存前，原目录文件不动

                // 模拟操作员在 Acrobat 里编辑并按 Ctrl+S 保存工作副本（写入新内容）
                string editedTemp = Path.Combine(_tempDir, "edited_saved.pdf");
                CreateLabelWithNotePdf(editedTemp, productLine: "S/N: A0001 EDITED", noteLine: "更改内容：S/N: A0001 - A0005");
                File.Copy(editedTemp, openedWorkPath, overwrite: true);
                byte[] editedBytes = File.ReadAllBytes(openedWorkPath);

                // 复制模式下即使手动保存工作副本也不得回写原目录
                AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = true);
                bool syncedInCopyMode = await presenter.TrySyncWorkingCopySaveToOriginalAsync(skipDebounce: true);
                Assert.False(syncedInCopyMode);
                Assert.Equal(originalBytes, File.ReadAllBytes(pdfPath));

                // 切回移动模式后，手动保存立即覆盖替换回原目录
                AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);
                bool synced = await presenter.TrySyncWorkingCopySaveToOriginalAsync(skipDebounce: true);
                Assert.True(synced);
                Assert.Equal(editedBytes, File.ReadAllBytes(pdfPath)); // 保存动作后已立刻覆盖替换回原目录！
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = origCopyMode);
            }
        }

        [Theory]
        [InlineData(false)] // 移动模式：删掉原目录原始文件 + 备份目录原始文件与工作副本
        [InlineData(true)]  // 复制模式：保留原目录原始文件，清理备份目录临时文件
        public async Task Presenter_WorkingCopySendToMonitor_TransfersAndCleansUpAccordingToMode(bool copyMode)
        {
            string sourceDir = Path.Combine(_tempDir, "source_mon_" + copyMode);
            string backupDir = Path.Combine(_tempDir, "backup_mon_" + copyMode);
            string monitorDir = Path.Combine(_tempDir, "monitor_mon_" + copyMode);
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);
            Directory.CreateDirectory(monitorDir);

            string pdfPath = Path.Combine(sourceDir, "job_A0001-A0002.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0002");

            bool origCopyMode = AppSettings.PitStopSerialOptions.SendToMonitorCopy;
            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = true;
                o.IncludeDetectedPrefix = false;
                o.SendToMonitorCopy = copyMode;
            });

            try
            {
                string openedWorkPath = null;
                using var view = new PitStopSerialFloatingForm();
                var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_mon_" + copyMode));
                using var presenter = new PitStopSerialPresenter(
                    view,
                    saveOptions: _ => { },
                    backupService: backupSvc,
                    openDroppedFile: p => openedWorkPath = p,
                    saveInAcrobat: p =>
                    {
                        // 模拟在 Acrobat 里已按预期生成 2 页并保存：保留黑字 S/N:，替换流水号为 A0001 / A0002
                        using var writer = new PdfWriter(p);
                        using var pdf = new PdfDocument(writer);
                        var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
                        foreach (string code in new[] { "S/N: A0001", "S/N: A0002" })
                        {
                            var pg = pdf.AddNewPage(new PageSize(300, 400));
                            var c = new PdfCanvas(pg);
                            c.BeginText().SetFontAndSize(font, 12).SetTextMatrix(40, 320).ShowText(code).EndText();
                        }
                        return new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                    },
                    closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                    getMonitorDirectory: () => monitorDir);

                await presenter.OpenDroppedAsync(pdfPath);
                string backupFile = presenter.CurrentBackupPath;
                Assert.NotNull(openedWorkPath);
                Assert.True(File.Exists(backupFile));
                Assert.True(File.Exists(openedWorkPath));

                bool sent = await presenter.SendToMonitorAsync();
                Assert.True(sent);

                string expectedMonitorFile = Path.Combine(monitorDir, Path.GetFileName(pdfPath));
                Assert.True(File.Exists(expectedMonitorFile));
                Assert.False(File.Exists(backupFile));
                Assert.False(File.Exists(openedWorkPath));
                Assert.Equal(copyMode, File.Exists(pdfPath));
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = origCopyMode);
            }
        }

        [UITheory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        public async Task Presenter_SendToMonitor_BlocksDroppedProductPrefixEvenWhenPrefixSwitchIsOff(
            bool productHasPrefix, bool finishedKeepsPrefix)
        {
            string tag = $"{productHasPrefix}_{finishedKeepsPrefix}";
            string sourceDir = Path.Combine(_tempDir, "source_sn_" + tag);
            string backupDir = Path.Combine(_tempDir, "backup_sn_" + tag);
            string monitorDir = Path.Combine(_tempDir, "monitor_sn_" + tag);
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);
            Directory.CreateDirectory(monitorDir);

            // 复现 SN测试 源文件：说明区带流水号与尺寸说明，正文视用例决定是否自带 S/N: 前缀
            string pdfPath = Path.Combine(sourceDir, "SN测试.pdf");
            CreateLabelWithNotePdf(
                pdfPath,
                productLine: productHasPrefix ? "S/N:GWMB10002BXII4666V1" : "GWMB10002BXII4666V1",
                noteLine: "流水号由S/N:GWMB10002BXII4666V1-GWMB10002BXII4715V1");
            // 补充一行尺寸说明，使成品尺寸 28x5 mm 与 50 页均走真实核对流程
            {
                string extraTemp = Path.Combine(sourceDir, "SN测试_with_size.pdf");
                using (var reader = new PdfReader(pdfPath))
                using (var writer = new PdfWriter(extraTemp))
                using (var pdf = new PdfDocument(reader, writer))
                {
                    var fontPath = FindAvailableTrueTypeFont();
                    var font = fontPath != null
                        ? PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.PREFER_EMBEDDED)
                        : PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    var canvas = new PdfCanvas(pdf.GetFirstPage());
                    canvas.BeginText().SetFontAndSize(font, 11).SetTextMatrix(40, 95)
                        .ShowText("一式一份，尺寸：28*5MM，白色贴纸，字体Arial").EndText();
                }
                File.Delete(pdfPath);
                File.Move(extraTemp, pdfPath);
            }

            bool origCopyMode = AppSettings.PitStopSerialOptions.SendToMonitorCopy;
            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = false;
                o.IncludeDetectedPrefix = false;
                o.SendToMonitorCopy = false;
            });

            try
            {
                var alerts = new List<(string Title, string Detail)>();
                using var view = new PitStopSerialFloatingForm();
                var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_sn_" + tag));
                using var presenter = new PitStopSerialPresenter(
                    view,
                    saveOptions: _ => { },
                    backupService: backupSvc,
                    openDroppedFile: _ => { },
                    saveInAcrobat: p =>
                    {
                        float w = 28f * 72f / 25.4f;
                        float h = 5f * 72f / 25.4f;
                        using var writer = new PdfWriter(p);
                        using var pdf = new PdfDocument(writer);
                        var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                        for (int n = 4666; n <= 4715; n++)
                        {
                            var pg = pdf.AddNewPage(new PageSize(w, h));
                            pg.SetTrimBox(new PdfRectangle(0, 0, w, h));
                            string text = (finishedKeepsPrefix ? "S/N:" : "") + $"GWMB10002BXII{n}V1";
                            new PdfCanvas(pg).BeginText().SetFontAndSize(font, 4.5f).SetTextMatrix(2, 4).ShowText(text).EndText();
                        }
                        return new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                    },
                    closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                    getMonitorDirectory: () => monitorDir,
                    showFinishedSizeAlert: (title, _, detail, expected, manualPages) =>
                    {
                        alerts.Add((title, detail));
                        return (false, expected, manualPages);
                    });

                await presenter.OpenDroppedAsync(pdfPath);
                bool sent = await presenter.SendToMonitorAsync();

                bool shouldBlock = productHasPrefix && !finishedKeepsPrefix;
                string monitorFile = Path.Combine(monitorDir, Path.GetFileName(pdfPath));
                if (shouldBlock)
                {
                    Assert.False(sent);
                    Assert.Single(alerts);
                    Assert.Contains("缺少前缀", alerts[0].Title);
                    Assert.Contains("缺少前缀 S/N:", alerts[0].Detail);
                    Assert.False(File.Exists(monitorFile));
                }
                else
                {
                    Assert.Empty(alerts);
                    Assert.True(sent);
                    Assert.True(File.Exists(monitorFile));
                }
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = origCopyMode);
            }
        }

        [UIFact]
        public async Task Presenter_BodySerialMismatch_InterceptsWithAmbiguityWarningAndTagsCanvasAfterRelease()
        {
            string sourceDir = Path.Combine(_tempDir, "source_ambig");
            string backupDir = Path.Combine(_tempDir, "backup_ambig");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            // 复现真实稿件：正文实印 V2026100001（11位，4个0），说明区写 V20261000001-V20261000045（12位，5个0）
            string pdfPath = Path.Combine(sourceDir, "R2 RP-109 KS-20.pdf");
            CreateLabelWithNotePdf(pdfPath,
                productLine: "V2026100001",
                noteLine: "编辑内容：V20261000001-V20261000045");
            byte[] originalBytes = File.ReadAllBytes(pdfPath);

            bool origAutoTag = AppSettings.PitStopSerialOptions.AutoTagFirstCodeColor;
            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = true;
            });

            try
            {
                var openedPaths = new List<string>();
                using var view = new PitStopSerialFloatingForm();
                view.Show();
                var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_ambig"));
                using var presenter = new PitStopSerialPresenter(
                    view,
                    saveOptions: _ => { },
                    backupService: backupSvc,
                    openDroppedFile: p => openedPaths.Add(p),
                    saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                    closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }));

                // 1. 拖入读取后：因上下位数歧义直接拦截，状态栏清晰报出歧义而非「未找到可改色文字」，且暂不改色
                await presenter.OpenDroppedAsync(pdfPath);
                var statusLabel = Assert.Single(view.Controls.Find("PitStopStatus", true));
                var releaseBtn = Assert.IsAssignableFrom<System.Windows.Forms.Button>(
                    Assert.Single(view.Controls.Find("PitStopQuickRelease", true)));
                var pasteBtn = Assert.IsAssignableFrom<System.Windows.Forms.Button>(
                    Assert.Single(view.Controls.Find("PitStopPasteFirst", true)));
                var recolorBtn = Assert.IsAssignableFrom<System.Windows.Forms.Button>(
                    Assert.Single(view.Controls.Find("PitStopRecolorFirstCode", true)));

                Assert.True(releaseBtn.Visible);
                Assert.False(pasteBtn.Enabled);
                Assert.False(recolorBtn.Enabled);
                Assert.Contains("流水号歧义", statusLabel.Text);
                Assert.Contains("V2026100001", statusLabel.Text);
                Assert.Contains("V20261000001", statusLabel.Text);
                Assert.DoesNotContain("未找到可改色文字", statusLabel.Text);
                Assert.Null(presenter.CurrentWorkingCopyPath);
                Assert.Equal(originalBytes, File.ReadAllBytes(pdfPath));

                // 2. 点「确认放行」并选择以说明区（12位 V20261000001~V20261000045）为准：
                //    立刻解锁填变量，并自动把画布上的正文占位码 V2026100001 标为专色 PitStop
                PitStopQuickReleaseRequest captured = null;
                presenter.QuickReleasePrompt = req =>
                {
                    captured = req;
                    return req.Bases[0].WithCount(45);
                };
                var onClick = typeof(System.Windows.Forms.Control).GetMethod("OnClick",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                onClick.Invoke(releaseBtn, new object[] { EventArgs.Empty });
                await presenter.PendingPostReleaseRecolorTask;

                Assert.NotNull(captured);
                Assert.True(captured.Bases.Count >= 2);
                Assert.Equal("V20261000001", captured.Bases[0].FirstCode);
                Assert.Equal("V2026100001", captured.Bases[1].FirstCode);
                Assert.NotNull(captured.BaseLabels);
                Assert.Contains("说明区", captured.BaseLabels[0]);
                Assert.Contains("正文实印", captured.BaseLabels[1]);

                Assert.True(pasteBtn.Enabled);
                Assert.False(releaseBtn.Visible);
                Assert.True(recolorBtn.Enabled);
                Assert.NotNull(presenter.CurrentWorkingCopyPath);
                Assert.True(File.Exists(presenter.CurrentWorkingCopyPath));

                var runs = InspectTextColors(presenter.CurrentWorkingCopyPath, 1);
                Assert.Contains(runs, r => r.TopY > 200 && r.Text.Contains("V2026100001") && r.IsTargetM88);
                Assert.All(runs.Where(r => r.TopY <= 200), r => Assert.False(r.IsTargetM88));
                Assert.Equal(originalBytes, File.ReadAllBytes(pdfPath));
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o => o.AutoTagFirstCodeColor = origAutoTag);
            }
        }

        [Fact]
        public async Task Presenter_AutoTagDoesNotOverwriteBlockingWarningInStatusBar()
        {
            string sourceDir = Path.Combine(_tempDir, "source_warn");
            string backupDir = Path.Combine(_tempDir, "backup_warn");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            // 复现用户截图场景：文件名 300张，但起止号推算为 220 号，触发「确认放行」拦截警告
            string pdfPath = Path.Combine(sourceDir, "629 HYS001 300张.pdf");
            CreateLabelWithNotePdf(pdfPath,
                productLine: "GCMS10012BXII4863V1",
                noteLine: "更改内容：S/N: GCMS10012BXII4863V1-GCMS10012BXII5082V1");

            bool origSmartDiff = AppSettings.PitStopSerialOptions.SmartDiff;
            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = true;
                o.IncludeDetectedPrefix = false;
                o.SmartDiff = true;
            });

            try
            {
                string openedWorkPath = null;
                using var view = new PitStopSerialFloatingForm();
                var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_warn"));
                using var presenter = new PitStopSerialPresenter(
                    view,
                    saveOptions: _ => { },
                    backupService: backupSvc,
                    openDroppedFile: p => openedWorkPath = p,
                    saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = false },
                    closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = false }));

                await presenter.OpenDroppedAsync(pdfPath);

                // 1. 标专色照常成功执行
                Assert.NotNull(openedWorkPath);
                var runs = InspectTextColors(openedWorkPath, 1);
                Assert.Contains(runs, r => r.TopY > 200 && r.Text.Contains("GCMS10012BXII4863V1") && r.IsTargetM88);

                // 2. 状态栏必须保留拦截原因，绝不能被「已将正文…标为专色 PitStop」顶掉，且允许自动换行显示完整内容
                var statusLabel = Assert.IsType<System.Windows.Forms.Label>(
                    Assert.Single(view.Controls.Find("PitStopStatus", true)));
                Assert.DoesNotContain("标为专色", statusLabel.Text);
                Assert.Contains("不一致", statusLabel.Text);
                Assert.False(statusLabel.AutoEllipsis);
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o => o.SmartDiff = origSmartDiff);
            }
        }

        [Fact]
        public async Task Presenter_ClosingTaggedWorkingCopyInAcrobat_AutoClearsHelperAndPreservesOriginal()
        {
            string sourceDir = Path.Combine(_tempDir, "source_close");
            string backupDir = Path.Combine(_tempDir, "backup_close");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "close_A0001-A0005.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0005");
            byte[] originalBytes = File.ReadAllBytes(pdfPath);

            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = true;
                o.IncludeDetectedPrefix = false;
            });

            bool simulatedAcrobatLock = false;
            string openedWorkPath = null;
            using var view = new PitStopSerialFloatingForm();
            var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_close"));
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: _ => { },
                backupService: backupSvc,
                openDroppedFile: p =>
                {
                    openedWorkPath = p;
                    simulatedAcrobatLock = true;
                },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = false },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = false }))
            {
                IsExternalFileLocked = _ => simulatedAcrobatLock
            };

            await presenter.OpenDroppedAsync(pdfPath);
            Assert.NotNull(openedWorkPath);
            Assert.True(File.Exists(openedWorkPath));

            // 1. Acrobat 正开着文件：保持数据不清空
            Assert.True(presenter.CheckExternalFileStillOpen());

            // 2. 模拟关闭文件释放锁：第 1 次检测防抖不误清，连续第 2 次确认关闭并自动清空助手！
            simulatedAcrobatLock = false;
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.False(presenter.CheckExternalFileStillOpen());

            var pageTag = Assert.IsType<System.Windows.Forms.Label>(
                Assert.Single(view.Controls.Find("PitStopPageTag", true)));
            Assert.Equal("待读取", pageTag.Text);
            Assert.False(File.Exists(openedWorkPath));
            Assert.Equal(originalBytes, File.ReadAllBytes(pdfPath));
        }

        [Fact]
        public async Task Presenter_ClosingTaggedWorkingCopyDetectedViaBridgeSnapshot_ClearsEvenWithoutFileLockAndWithinQuietWindow()
        {
            string sourceDir = Path.Combine(_tempDir, "source_bridge_close");
            string backupDir = Path.Combine(_tempDir, "backup_bridge_close");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "bridge_A0001-A0005.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0005");

            DateTime fakeNow = new DateTime(2026, 12, 8, 5, 0, 0, DateTimeKind.Utc);
            var bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.NoActiveDoc);
            string openedWorkPath = null;

            using var view = new PitStopSerialFloatingForm();
            var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_bridge_close"));
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: _ => { },
                backupService: backupSvc,
                openDroppedFile: p =>
                {
                    openedWorkPath = p;
                    bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OpenActive, p);
                },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }))
            {
                UtcNowProvider = () => fakeNow,
                CheckExternalBridgeState = _ => bridgeState,
                HasExternalDocumentView = _ => false,
                // 模拟小文件未加写锁的场景：仅靠桥接快照也必须准确感知打开与关闭
                IsExternalFileLocked = _ => false
            };

            Assert.True(await presenter.OpenPathAsync(pdfPath, 1));
            Assert.True(await presenter.RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: true));
            Assert.NotNull(openedWorkPath);

            // 1. 打开后 0.5 秒（仍在 2 秒静默期内）：桥接快照确认已打开
            fakeNow = fakeNow.AddSeconds(0.5);
            Assert.True(presenter.CheckExternalFileStillOpen());

            // 2. 打开后 1.0 秒用户秒关工作副本（仍在 2 秒静默期内）：桥接返回 NoActiveDoc，连续两次即清空
            bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.NoActiveDoc);
            fakeNow = fakeNow.AddSeconds(0.5);
            Assert.True(presenter.CheckExternalFileStillOpen());
            fakeNow = fakeNow.AddSeconds(0.5);
            Assert.False(presenter.CheckExternalFileStillOpen());

            var pageTag = Assert.IsType<System.Windows.Forms.Label>(
                Assert.Single(view.Controls.Find("PitStopPageTag", true)));
            Assert.Equal("待读取", pageTag.Text);
            Assert.False(File.Exists(openedWorkPath));
        }

        [Fact]
        public async Task Presenter_ClosingTaggedWorkingCopyWhenAnotherPdfRemainsOpen_ClearsPromptly()
        {
            string sourceDir = Path.Combine(_tempDir, "source_other_doc");
            string backupDir = Path.Combine(_tempDir, "backup_other_doc");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "other_A0001-A0005.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0005");

            DateTime fakeNow = new DateTime(2026, 12, 8, 5, 10, 0, DateTimeKind.Utc);
            var bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.NoActiveDoc);
            bool hasView = false;
            bool hasLock = false;

            using var view = new PitStopSerialFloatingForm();
            var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_other_doc"));
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: _ => { },
                backupService: backupSvc,
                openDroppedFile: p =>
                {
                    bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OpenActive, p);
                    hasView = true;
                    hasLock = true;
                },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }))
            {
                UtcNowProvider = () => fakeNow,
                CheckExternalBridgeState = _ => bridgeState,
                HasExternalDocumentView = _ => hasView,
                IsExternalFileLocked = _ => hasLock
            };

            Assert.True(await presenter.OpenPathAsync(pdfPath, 1));
            Assert.True(await presenter.RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: true));

            // 1. 确认已打开，然后用户临时切到另一份 PDF（工作副本仍在后台打开，有锁/有窗口）-> 绝不误清
            fakeNow = fakeNow.AddSeconds(2.5);
            Assert.True(presenter.CheckExternalFileStillOpen());
            bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OtherDocActive, @"D:\other\next.pdf");
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.True(presenter.CheckExternalFileStillOpen());

            // 2. 用户关闭工作副本后，Acrobat 显示同名原文件（窗口撞名但工作副本已无锁）-> 连续两次确认后清空
            bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OtherDocActive, pdfPath);
            hasLock = false;
            hasView = true;
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.False(presenter.CheckExternalFileStillOpen());

            var pageTag = Assert.IsType<System.Windows.Forms.Label>(
                Assert.Single(view.Controls.Find("PitStopPageTag", true)));
            Assert.Equal("待读取", pageTag.Text);
        }

        [Fact]
        public async Task Presenter_TaggedWorkingCopyClosedBeforeFirstObservedOpen_ClearsAfterGracePeriod()
        {
            string sourceDir = Path.Combine(_tempDir, "source_grace_close");
            string backupDir = Path.Combine(_tempDir, "backup_grace_close");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "grace_A0001-A0005.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0005");

            DateTime fakeNow = new DateTime(2026, 12, 8, 5, 20, 0, DateTimeKind.Utc);
            using var view = new PitStopSerialFloatingForm();
            var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_grace_close"));
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: _ => { },
                backupService: backupSvc,
                openDroppedFile: _ => { },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }))
            {
                UtcNowProvider = () => fakeNow,
                CheckExternalBridgeState = _ => new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.NoActiveDoc),
                HasExternalDocumentView = _ => false,
                IsExternalFileLocked = _ => false
            };

            Assert.True(await presenter.OpenPathAsync(pdfPath, 1));
            Assert.True(await presenter.RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: true));

            // 宽限期内（未见过打开过）：不提前清空
            fakeNow = fakeNow.AddSeconds(3.0);
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.True(presenter.CheckExternalFileStillOpen());

            // 超过 6 秒宽限期仍确认未打开：不再永久挂死，连续两次确认后清空
            fakeNow = fakeNow.AddSeconds(4.0);
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.False(presenter.CheckExternalFileStillOpen());

            var pageTag = Assert.IsType<System.Windows.Forms.Label>(
                Assert.Single(view.Controls.Find("PitStopPageTag", true)));
            Assert.Equal("待读取", pageTag.Text);
        }

        [Fact]
        public async Task Presenter_NoActiveDocSnapshotDoesNotPrematurelyClearWhileFileStillLockedByAcrobat()
        {
            string sourceDir = Path.Combine(_tempDir, "source_lock_guard");
            string backupDir = Path.Combine(_tempDir, "backup_lock_guard");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "lock_guard_A0001-A0005.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0005");

            DateTime fakeNow = new DateTime(2026, 12, 8, 8, 43, 33, DateTimeKind.Utc);
            bool fileLockedByAcrobat = true;

            using var view = new PitStopSerialFloatingForm();
            var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_lock_guard"));
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: _ => { },
                backupService: backupSvc,
                openDroppedFile: _ => { },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }))
            {
                UtcNowProvider = () => fakeNow,
                // 模拟快照滞后仍报 NoActiveDoc，但 Acrobat 实际正独占锁着工作副本
                CheckExternalBridgeState = _ => new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.NoActiveDoc),
                HasExternalDocumentView = _ => false,
                IsExternalFileLocked = _ => fileLockedByAcrobat
            };

            Assert.True(await presenter.OpenPathAsync(pdfPath, 1));
            Assert.True(await presenter.RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: true));

            // 超过 2 秒静默期甚至 6 秒宽限期：只要磁盘文件仍被 Acrobat 锁定，绝不误清空当前稿！
            fakeNow = fakeNow.AddSeconds(2.5);
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.True(presenter.CheckExternalFileStillOpen());
            fakeNow = fakeNow.AddSeconds(6.0);
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.True(presenter.CheckExternalFileStillOpen());

            var pageTag = Assert.IsType<System.Windows.Forms.Label>(
                Assert.Single(view.Controls.Find("PitStopPageTag", true)));
            Assert.NotEqual("待读取", pageTag.Text);

            // 直到文件真正释放锁，连续两次确认后才正常清空
            fileLockedByAcrobat = false;
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.False(presenter.CheckExternalFileStillOpen());
            Assert.Equal("待读取", pageTag.Text);
        }

        [Fact]
        public async Task Presenter_SwitchingToOtherTabWithoutClosingSmallPdf_PausesFillWithoutClearingAndResumesOnReturn()
        {
            string sourceDir = Path.Combine(_tempDir, "source_tab_switch");
            string backupDir = Path.Combine(_tempDir, "backup_tab_switch");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "tab_switch_A0001-A0005.pdf");
            CreateLabelWithNotePdf(pdfPath, productLine: "S/N: A0001", noteLine: "更改内容：S/N: A0001 - A0005");

            DateTime fakeNow = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
            var bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.NoActiveDoc);
            bool comSaysStillOpen = true;
            string openedWorkPath = null;

            using var view = new PitStopSerialFloatingForm();
            var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_tab_switch"));
            using var presenter = new PitStopSerialPresenter(
                view,
                saveOptions: _ => { },
                backupService: backupSvc,
                openDroppedFile: p =>
                {
                    openedWorkPath = p;
                    bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OpenActive, p);
                },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }))
            {
                UtcNowProvider = () => fakeNow,
                CheckExternalBridgeState = _ => bridgeState,
                // 模拟小文件未加写锁、且新版 Acrobat 后台标签页不露子窗口标题
                HasExternalDocumentView = _ => false,
                IsExternalFileLocked = _ => false,
                IsDocumentOpenInAcrobatProbe = _ => comSaysStillOpen
            };

            Assert.True(await presenter.OpenPathAsync(pdfPath, 1));
            Assert.True(await presenter.RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: true));
            Assert.NotNull(openedWorkPath);

            var pageTag = Assert.IsType<System.Windows.Forms.Label>(Assert.Single(view.Controls.Find("PitStopPageTag", true)));
            var pasteBtn = Assert.IsAssignableFrom<System.Windows.Forms.Button>(Assert.Single(view.Controls.Find("PitStopPasteFirst", true)));
            var status = Assert.Single(view.Controls.Find("PitStopStatus", true));

            fakeNow = fakeNow.AddSeconds(2.5);
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.True(pasteBtn.Enabled);

            // 1. 切去查看另一份 PDF（未关闭原稿）：不清空助手，仅锁住填变量并给出防串稿提示
            bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OtherDocActive, @"D:\other\B.pdf");
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.Equal("P1/1", pageTag.Text);
            Assert.False(pasteBtn.Enabled);
            Assert.Contains("当前已切到其他 PDF", status.Text);

            // 2. 切回原稿标签页：立刻自动解锁填变量并恢复状态
            bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OpenActive, openedWorkPath);
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.True(pasteBtn.Enabled);
            Assert.DoesNotContain("当前已切到其他 PDF", status.Text);

            // 3. 在其他标签页上把原稿真正关闭（COM 确认已不在打开列表）：连续两次确认后清空
            bridgeState = new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OtherDocActive, @"D:\other\B.pdf");
            comSaysStillOpen = false;
            Assert.True(presenter.CheckExternalFileStillOpen());
            Assert.False(presenter.CheckExternalFileStillOpen());
            Assert.Equal("待读取", pageTag.Text);
        }

        [Fact]
        public void FloatingForm_PlanC_ContainsAutoTagControlsAndDispatchesCommands()
        {
            using var view = new PitStopSerialFloatingForm();
            var received = new List<PitStopHelperCommand>();
            view.Command += cmd => received.Add(cmd);

            var toggle = Assert.Single(view.Controls.Find("PitStopAutoTagToggle", true));
            var recolor = Assert.IsAssignableFrom<System.Windows.Forms.Button>(
                Assert.Single(view.Controls.Find("PitStopRecolorFirstCode", true)));

            view.UpdateFirstCodeColorState(autoTagEnabled: true, isTagged: false, busy: false, canTag: true);
            Assert.True(recolor.Enabled);
            Assert.Equal("标色", recolor.Text);

            var onClick = typeof(System.Windows.Forms.Control).GetMethod("OnClick",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            onClick.Invoke(toggle, new object[] { EventArgs.Empty });
            onClick.Invoke(recolor, new object[] { EventArgs.Empty });

            Assert.Contains(PitStopHelperCommand.ToggleAutoTagColor, received);
            Assert.Contains(PitStopHelperCommand.RecolorFirstCode, received);
        }

        [Fact]
        public async Task Presenter_MetroCartonLabel_LeftProductRightNote_RecolorsOnlyLeftCodeAndBuildsPageCountTemplate()
        {
            string sourceDir = Path.Combine(_tempDir, "source_metro");
            string backupDir = Path.Combine(_tempDir, "backup_metro");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(backupDir);

            string pdfPath = Path.Combine(sourceDir, "281_HYS000022_100张_MGB-578外箱贴纸.pdf");
            CreateLeftRightCartonLabelPdf(pdfPath);

            bool origAutoTag = AppSettings.PitStopSerialOptions.AutoTagFirstCodeColor;
            string origVariable = AppSettings.PitStopSerialOptions.Variable;
            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.AutoTagFirstCodeColor = true;
                o.IncludeDetectedPrefix = false;
                o.Variable = "%Page Number%";
            });

            try
            {
                string openedWorkPath = null;
                using var view = new PitStopSerialFloatingForm();
                var backupSvc = new PitStopBackupService(backupDir, Path.Combine(_tempDir, "logs_metro"));
                using var presenter = new PitStopSerialPresenter(
                    view,
                    saveOptions: _ => { },
                    backupService: backupSvc,
                    openDroppedFile: p => openedWorkPath = p,
                    saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = false },
                    closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = false }));

                await presenter.OpenDroppedAsync(pdfPath);

                // 1. 左侧正文中的 "1-100" 必须被标为专色 PitStop；同行的 "China"/"1" 以及右侧说明区里的 "1-100到100-100" 绝不被误改
                Assert.NotNull(openedWorkPath);
                var runs = InspectTextColors(openedWorkPath, 1);
                Assert.Contains(runs, r => r.LeftX < 250 && r.Text.Contains("1-100") && r.IsTargetM88);
                Assert.DoesNotContain(runs, r => r.LeftX < 250 && r.Text.Contains("China") && r.IsTargetM88);
                Assert.DoesNotContain(runs, r => r.LeftX >= 250 && r.IsTargetM88);

                // 2. 智能预检填变量值：模板为 "%Page Number%-%Page Count%"，页数 100，尺寸 74×105 mm，字号 9 pt
                var values = presenter.BuildSmartPreflightValues();
                Assert.NotNull(values);
                Assert.Equal("%Page Number%-%Page Count%", values.TemplateText);
                Assert.Equal("1-100", values.FirstCode);
                Assert.Equal("100-100", values.LastCode);
                Assert.Equal(100, values.PageCount);
                Assert.Equal("74", values.FinishedWidthMm);
                Assert.Equal("105", values.FinishedHeightMm);
                Assert.Equal("9", values.FontSizePt);
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o =>
                {
                    o.AutoTagFirstCodeColor = origAutoTag;
                    o.Variable = origVariable;
                });
            }
        }

        private void CreateLeftRightCartonLabelPdf(string path)
        {
            string fontPath = FindAvailableTrueTypeFont();
            using var writer = new PdfWriter(path);
            using var pdf = new PdfDocument(writer);
            var page = pdf.AddNewPage(new PageSize(600, 420));
            var latinBold = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
            var latinRegular = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            var cjkFont = fontPath != null
                ? PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED)
                : latinRegular;

            var canvas = new PdfCanvas(page);
            canvas.SetFillColor(ColorConstants.BLACK);

            // 左侧：竖版外箱贴纸成品区（x: 36..190, y: 100..330，低于右侧「更改内容：」顶边）
            canvas.BeginText();
            canvas.SetFontAndSize(latinBold, 11);
            canvas.SetTextMatrix(40, 320);
            canvas.ShowText("METRO PROFESSIONAL");
            canvas.SetFontAndSize(latinRegular, 7);
            canvas.SetTextMatrix(40, 260);
            canvas.ShowText("Origin       Qty      Carton No.");
            canvas.SetFontAndSize(latinRegular, 8);
            canvas.SetTextMatrix(40, 140);
            canvas.ShowText("China");
            canvas.SetTextMatrix(95, 140);
            canvas.ShowText("1");
            canvas.SetFontAndSize(latinBold, 9);
            canvas.SetTextMatrix(135, 140);
            canvas.ShowText("1-100");
            canvas.SetFontAndSize(latinRegular, 7);
            canvas.SetTextMatrix(40, 110);
            canvas.ShowText("Art. 4337231789463");
            canvas.EndText();

            // 右侧：客户更改说明区（x: 260..540, y: 150..260）
            canvas.BeginText();
            canvas.SetFontAndSize(cjkFont, 11);
            canvas.SetTextMatrix(260, 255);
            canvas.ShowText("更改内容：");
            canvas.SetTextMatrix(260, 230);
            canvas.ShowText("Production Date：13.12.2026");
            canvas.SetTextMatrix(260, 205);
            canvas.ShowText("Carton No.：1-100到100-100");
            canvas.SetTextMatrix(260, 180);
            canvas.ShowText("一式一份，白色贴纸");
            canvas.SetTextMatrix(260, 155);
            canvas.ShowText("尺寸：74*105MM");
            canvas.EndText();
        }

        [Fact]
        public void RecolorFirstCode_LeftRightSplitSameBaselineAsAnchor_DoesNotMergeAcrossGutter()
        {
            string fontPath = FindAvailableTrueTypeFont();
            if (fontPath == null)
                return;

            string pdfPath = Path.Combine(_tempDir, "lr_same_baseline_anchor.pdf");
            string outPath = Path.Combine(_tempDir, "lr_same_baseline_anchor_out.pdf");

            using (var writer = new PdfWriter(pdfPath))
            using (var pdf = new PdfDocument(writer))
            {
                var page = pdf.AddNewPage(new PageSize(595, 564));
                var latinFont = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var cjkFont = PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED);
                var canvas = new PdfCanvas(page);
                canvas.SetFillColor(ColorConstants.BLACK);

                // 左侧表格内容与右侧「更改内容：」处于同一水平基线（约 24pt 跨栏间距），不能拼成一条横行
                canvas.BeginText();
                canvas.SetFontAndSize(latinFont, 7);
                canvas.SetTextMatrix(140, 440);
                canvas.ShowText("XPO Logistics,");
                canvas.SetTextMatrix(60, 380);
                canvas.ShowText("ABX050.BRU");
                canvas.SetTextMatrix(150, 380);
                canvas.ShowText("0863136001001 46");
                canvas.SetTextMatrix(150, 310);
                canvas.ShowText("26.12.2026");
                canvas.SetTextMatrix(232, 260);
                canvas.ShowText("1-100");
                canvas.EndText();

                canvas.BeginText();
                canvas.SetFontAndSize(cjkFont, 16);
                canvas.SetTextMatrix(290, 380);
                canvas.ShowText("更改内容：");
                canvas.SetTextMatrix(290, 310);
                canvas.ShowText("Carton No.：1-100到100-100");
                canvas.EndText();
            }

            var anchors = new[] { "更改内容", "修改内容", "铭牌尺寸", "贴纸尺寸", "条码尺寸", "流水号编辑", "流水号由", "编辑内容" };
            var res = PitStopFirstCodeColorService.RecolorFirstCode(
                pdfPath, 1, "1-100", "", RectangleF.Empty, RectangleF.Empty, anchors,
                outputPath: outPath);

            Assert.Equal(PitStopFirstCodeColorStatus.Success, res.Status);
            Assert.Equal(1, res.MatchedCount);

            var runs = InspectTextColors(outPath, 1);
            Assert.Contains(runs, r => r.LeftX < 260 && r.Text.Contains("1-100") && r.IsTargetM88);
            Assert.All(runs.Where(r => r.LeftX >= 280), r => Assert.False(r.IsTargetM88));
        }

        private void CreateLabelWithNotePdf(string path, string productLine, string noteLine)
        {
            string fontPath = FindAvailableTrueTypeFont();
            using var writer = new PdfWriter(path);
            using var pdf = new PdfDocument(writer);
            var page = pdf.AddNewPage(new PageSize(520, 400));
            var latinFont = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
            var cjkFont = fontPath != null
                ? PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED)
                : latinFont;

            var canvas = new PdfCanvas(page);
            canvas.SetFillColor(ColorConstants.BLACK);

            // 上半部：成品正文区
            canvas.BeginText();
            canvas.SetFontAndSize(latinFont, 11);
            canvas.SetTextMatrix(40, 350);
            canvas.ShowText("MODEL: XK-900");
            canvas.SetFontAndSize(latinFont, 12);
            canvas.SetTextMatrix(40, 320);
            canvas.ShowText(productLine);
            canvas.EndText();

            // 下半部：修改说明区
            canvas.BeginText();
            canvas.SetFontAndSize(cjkFont, 10);
            canvas.SetTextMatrix(40, 120);
            canvas.ShowText(fontPath != null ? noteLine : "流水号由 S/N: A0001 - A0500");
            canvas.EndText();
        }

        private static string FindAvailableTrueTypeFont()
        {
            string[] candidates =
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Fonts", "NotoSansSC-Regular.ttf"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Fonts", "simhei.ttf"),
                @"C:\Windows\Fonts\simhei.ttf",
                @"C:\Windows\Fonts\arial.ttf"
            };
            return candidates.FirstOrDefault(File.Exists);
        }

        private sealed class ColoredTextRun
        {
            public string Text { get; set; }
            public float LeftX { get; set; }
            public float TopY { get; set; }
            public bool IsTargetM88 { get; set; }
        }

        private static List<ColoredTextRun> InspectTextColors(string pdfPath, int pageNumber)
        {
            var runs = new List<ColoredTextRun>();
            using var reader = new PdfReader(pdfPath);
            using var pdf = new PdfDocument(reader);
            var listener = new ColorInspectListener(runs);
            new PdfCanvasProcessor(listener).ProcessPageContent(pdf.GetPage(pageNumber));
            return runs;
        }

        private sealed class ColorInspectListener : IEventListener
        {
            private readonly List<ColoredTextRun> _runs;
            public ColorInspectListener(List<ColoredTextRun> runs) => _runs = runs;
            public ICollection<EventType> GetSupportedEvents() => new[] { EventType.RENDER_TEXT };

            public void EventOccurred(IEventData data, EventType type)
            {
                if (!(data is TextRenderInfo info))
                    return;
                string text = info.GetText();
                if (string.IsNullOrEmpty(text))
                    return;

                Color fill = info.GetFillColor();
                bool isPitStopSpot = false;
                if (fill is Separation separation)
                {
                    var cs = separation.GetColorSpace() as PdfSpecialCs.Separation;
                    string spotName = cs?.GetName()?.GetValue();
                    float[] tint = separation.GetColorValue();
                    var csArr = cs?.GetPdfObject() as PdfArray;
                    var tintFn = csArr != null && csArr.Size() >= 4 ? csArr.GetAsDictionary(3) : null;
                    var c1 = tintFn?.GetAsArray(PdfName.C1);
                    bool altIsM88 = c1 != null && c1.Size() == 4 &&
                        Math.Abs(c1.GetAsNumber(0).FloatValue() - 0f) < 0.005f &&
                        Math.Abs(c1.GetAsNumber(1).FloatValue() - 0.88f) < 0.005f &&
                        Math.Abs(c1.GetAsNumber(2).FloatValue() - 0f) < 0.005f &&
                        Math.Abs(c1.GetAsNumber(3).FloatValue() - 0f) < 0.005f;

                    isPitStopSpot = string.Equals(spotName, PitStopFirstCodeColorService.SpotColorName, StringComparison.Ordinal) &&
                        tint != null && tint.Length == 1 && Math.Abs(tint[0] - 1f) < 0.005f &&
                        altIsM88;
                }

                float x = info.GetBaseline().GetStartPoint().Get(Vector.I1);
                float y = info.GetBaseline().GetStartPoint().Get(Vector.I2);
                _runs.Add(new ColoredTextRun { Text = text, LeftX = x, TopY = y, IsTargetM88 = isPitStopSpot });
            }
        }
    }
}
