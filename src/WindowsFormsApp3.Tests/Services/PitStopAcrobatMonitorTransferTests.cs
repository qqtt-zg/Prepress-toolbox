using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;
using Path = System.IO.Path;
using PdfRectangle = iText.Kernel.Geom.Rectangle;

namespace WindowsFormsApp3.Tests.Services
{
    [Collection("AppSettingsSerial")]
    public sealed class PitStopAcrobatMonitorTransferTests : IDisposable
    {
        private readonly string _tempRoot;
        private readonly string _sourceDir;
        private readonly string _monitorDir;
        private readonly bool _originalCopyPref;

        public PitStopAcrobatMonitorTransferTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "PitStopMonitorTransferTests_" + Guid.NewGuid().ToString("N"));
            _sourceDir = Path.Combine(_tempRoot, "source");
            _monitorDir = Path.Combine(_tempRoot, "monitor");
            Directory.CreateDirectory(_sourceDir);
            Directory.CreateDirectory(_monitorDir);
            _originalCopyPref = AppSettings.PitStopSerialOptions.SendToMonitorCopy;
        }

        public void Dispose()
        {
            AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = _originalCopyPref);
            try
            {
                if (Directory.Exists(_tempRoot))
                    Directory.Delete(_tempRoot, true);
            }
            catch { }
        }

        [Fact]
        public void NormalizeAcrobatJsPath_ConvertsDriveAndUncPaths()
        {
            Assert.Equal(@"D:\来稿\2026\测试.pdf",
                PitStopAcrobatMonitorTransferService.NormalizeAcrobatJsPath("/d/来稿/2026/测试.pdf"));
            Assert.Equal(@"\\server\share\订单.pdf",
                PitStopAcrobatMonitorTransferService.NormalizeAcrobatJsPath("//server/share/订单.pdf"));
        }

        [Fact]
        public void TransferToMonitorDirectory_HandlesCopyMoveAndDuplicateNames()
        {
            string fileA = Path.Combine(_sourceDir, "稿件A.pdf");
            WritePdf(fileA, 28f, 5f);

            // 1. 复制模式：保留原文件
            var copy1 = PitStopAcrobatMonitorTransferService.TransferToMonitorDirectory(fileA, _monitorDir, copyMode: true);
            Assert.True(copy1.Success);
            Assert.True(File.Exists(fileA));
            Assert.Equal(Path.Combine(_monitorDir, "稿件A.pdf"), copy1.TargetPath);
            Assert.True(File.Exists(copy1.TargetPath));

            // 2. 再次复制同名文件：自动加 _1 避免覆盖
            var copy2 = PitStopAcrobatMonitorTransferService.TransferToMonitorDirectory(fileA, _monitorDir, copyMode: true);
            Assert.True(copy2.Success);
            Assert.Equal(Path.Combine(_monitorDir, "稿件A_1.pdf"), copy2.TargetPath);
            Assert.True(File.Exists(copy2.TargetPath));

            // 3. 移动模式：原文件被安全移走并避免覆盖已有同名文件
            var moveRes = PitStopAcrobatMonitorTransferService.TransferToMonitorDirectory(fileA, _monitorDir, copyMode: false);
            Assert.True(moveRes.Success);
            Assert.False(File.Exists(fileA));
            Assert.Equal(Path.Combine(_monitorDir, "稿件A_2.pdf"), moveRes.TargetPath);
            Assert.True(File.Exists(moveRes.TargetPath));

            // 4. 已在监控目录下的文件执行移动：友好提示且不删原文件
            var sameDirMove = PitStopAcrobatMonitorTransferService.TransferToMonitorDirectory(moveRes.TargetPath, _monitorDir, copyMode: false);
            Assert.True(sameDirMove.Success);
            Assert.True(sameDirMove.AlreadyInTargetDir);
            Assert.True(File.Exists(moveRes.TargetPath));
        }

        [UIFact]
        public async Task SendToMonitorAsync_SavesVerifiesClosesAndMovesInOrder()
        {
            AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);
            string pdfPath = Path.Combine(_sourceDir, "成品合格.pdf");
            WritePdf(pdfPath, 28f, 5f);

            var callOrder = new List<string>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                saveInAcrobat: path =>
                {
                    callOrder.Add("save");
                    return new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                },
                closeInAcrobat: (path, token) =>
                {
                    callOrder.Add("close");
                    return Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                },
                getMonitorDirectory: () => _monitorDir);

            await presenter.OpenPathAsync(pdfPath, 1);
            typeof(PitStopSerialPresenter).GetField("_targetSize", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(presenter, new SizeF(28f, 5f));

            bool ok = await presenter.SendToMonitorAsync();
            Assert.True(ok);
            Assert.Equal(new[] { "save", "close" }, callOrder.ToArray());
            Assert.False(File.Exists(pdfPath));
            Assert.True(File.Exists(Path.Combine(_monitorDir, "成品合格.pdf")));
        }

        [UIFact]
        public async Task SendToMonitorAsync_BlocksWhenVerificationFailsAndKeepsDocumentOpen()
        {
            AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);
            string pdfPath = Path.Combine(_sourceDir, "尺寸错误稿.pdf");
            WritePdf(pdfPath, 31f, 9f);

            bool closeCalled = false;
            var alerts = new List<string>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                showFinishedSizeAlert: (title, _, _, expected, manualPages) =>
                {
                    alerts.Add(title);
                    return (false, expected, manualPages);
                },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) =>
                {
                    closeCalled = true;
                    return Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                },
                getMonitorDirectory: () => _monitorDir);

            await presenter.OpenPathAsync(pdfPath, 1);
            typeof(PitStopSerialPresenter).GetField("_targetSize", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(presenter, new SizeF(28f, 5f));

            bool ok = await presenter.SendToMonitorAsync();
            Assert.False(ok);
            Assert.False(closeCalled);
            Assert.Single(alerts);
            Assert.Contains("尺寸不符", alerts[0]);
            Assert.True(File.Exists(pdfPath));
            Assert.False(File.Exists(Path.Combine(_monitorDir, "尺寸错误稿.pdf")));
        }

        [UIFact]
        public async Task SendToMonitorAsync_StopsBeforeVerificationWhenAcrobatSaveFails()
        {
            AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);
            string pdfPath = Path.Combine(_sourceDir, "未保存原稿.pdf");
            WritePdf(pdfPath, 198.97f, 149.93f);

            bool closeCalled = false;
            var alerts = new List<string>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                showFinishedSizeAlert: (title, _, _, expected, manualPages) =>
                {
                    alerts.Add(title);
                    return (false, expected, manualPages);
                },
                saveInAcrobat: _ => new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = true,
                    Message = "无法连接 Acrobat 自动保存，请先按 Ctrl+S 保存后重试。"
                },
                closeInAcrobat: (_, _) =>
                {
                    closeCalled = true;
                    return Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                },
                getMonitorDirectory: () => _monitorDir);

            await presenter.OpenPathAsync(pdfPath, 1);
            typeof(PitStopSerialPresenter).GetField("_targetSize", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(presenter, new SizeF(28f, 5f));

            bool ok = await presenter.SendToMonitorAsync();
            Assert.False(ok);
            Assert.False(closeCalled);
            Assert.Empty(alerts);
            Assert.True(File.Exists(pdfPath));
            Assert.False(File.Exists(Path.Combine(_monitorDir, "未保存原稿.pdf")));
        }

        [UIFact]
        public async Task SendToMonitorAsync_NotifiesUserExplicitlyWhenSaveOrCloseFails()
        {
            AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);
            string pdfPath = Path.Combine(_sourceDir, "未移动提醒稿.pdf");
            WritePdf(pdfPath, 28f, 5f);

            var transferAlerts = new List<(string Title, string Message)>();
            bool failSave = true;
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                saveInAcrobat: _ => failSave
                    ? new AcrobatDocActionResult { Success = false, DocumentWasOpen = true, Message = "Acrobat 自动保存未完成。" }
                    : new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = true,
                    Message = "文件仍被 Acrobat 占用。"
                }),
                getMonitorDirectory: () => _monitorDir)
            {
                TransferAlertHandler = (title, message) => transferAlerts.Add((title, message))
            };

            await presenter.OpenPathAsync(pdfPath, 1);
            typeof(PitStopSerialPresenter).GetField("_targetSize", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(presenter, new SizeF(28f, 5f));

            // 1. 保存失败未移动：必须强提醒用户
            Assert.False(await presenter.SendToMonitorAsync());
            Assert.Single(transferAlerts);
            Assert.Contains("未移动", transferAlerts[0].Title);
            Assert.Contains("未移动提醒稿.pdf", transferAlerts[0].Message);

            // 2. 关闭标签页失败未移动：必须强提醒用户
            failSave = false;
            transferAlerts.Clear();
            Assert.False(await presenter.SendToMonitorAsync());
            Assert.Single(transferAlerts);
            Assert.Contains("未移动", transferAlerts[0].Title);
            Assert.Contains("文件仍被 Acrobat 占用", transferAlerts[0].Message);
            Assert.True(File.Exists(pdfPath));
            Assert.False(File.Exists(Path.Combine(_monitorDir, "未移动提醒稿.pdf")));
        }

        [UIFact]
        public async Task SendToMonitorAsync_NotifiesUserWhenOriginalFileCannotBeDeletedAfterWorkCopyMove()
        {
            AppSettings.UpdatePitStopSerialOptions(o =>
            {
                o.SendToMonitorCopy = false;
                o.AutoTagFirstCodeColor = true;
            });

            string pdfPath = Path.Combine(_sourceDir, "原稿被占_A0001.pdf");
            using (var pdf = new PdfDocument(new PdfWriter(pdfPath)))
            {
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var page = pdf.AddNewPage(new iText.Kernel.Geom.PageSize(200, 300));
                var c = new PdfCanvas(page);
                c.BeginText().SetFontAndSize(font, 12).SetTextMatrix(20, 240).ShowText("A0001").EndText();
                c.BeginText().SetFontAndSize(font, 12).SetTextMatrix(20, 60).ShowText("S/N: A0001-A0001").EndText();
            }

            var transferAlerts = new List<(string Title, string Message)>();
            string backupDir = Path.Combine(_tempRoot, "backup_locked_orig");
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                backupService: new PitStopBackupService(backupDir, Path.Combine(_tempRoot, "logs_locked_orig")),
                openDroppedFile: _ => { },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                getMonitorDirectory: () => _monitorDir)
            {
                TransferAlertHandler = (title, message) => transferAlerts.Add((title, message))
            };

            await presenter.OpenDroppedAsync(pdfPath);
            Assert.NotNull(presenter.CurrentWorkingCopyPath);

            // 模拟原目录原始文件正被其他程序锁住无法删除
            using (var holdOrigLock = new FileStream(pdfPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                bool ok = await presenter.SendToMonitorAsync();
                Assert.True(ok);
                Assert.True(File.Exists(Path.Combine(_monitorDir, "原稿被占_A0001.pdf")));
                Assert.Single(transferAlerts);
                Assert.Contains("原目录旧文件未移走", transferAlerts[0].Title);
                Assert.Contains("请勿重复送入", transferAlerts[0].Message);
            }
        }

        [UIFact]
        public async Task SendToMonitorAsync_BlocksWhenDuplicateCopiesOnlyGeneratedSingleCopyPages()
        {
            AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);
            string pdfPath = Path.Combine(_sourceDir, "690 HYS000165 100张 YT-051 EF-082 YG-04621铭牌.pdf");
            WritePdf(pdfPath, 297f, 210f);

            bool closeCalled = false;
            int pagesToSave = 50;
            var alerts = new List<(string Title, string Details)>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                showFinishedSizeAlert: (title, _, details, expected, manualPages) =>
                {
                    alerts.Add((title, details));
                    return (false, expected, manualPages);
                },
                saveInAcrobat: path =>
                {
                    WriteMultiPagePdf(path, 49f, 49f, pagesToSave, "25391270462100001", "25391270462100050");
                    return new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                },
                closeInAcrobat: (_, _) =>
                {
                    closeCalled = true;
                    return Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                },
                getMonitorDirectory: () => _monitorDir);

            await presenter.OpenPathAsync(pdfPath, 1);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
            type.GetField("_ocrSerial", flags).SetValue(presenter,
                "25391270462100001\n亚银过塑，底色保留，尺寸：45*45MM，一式两份\n更改内容：\nS.N:25391270462100001-25391270462100050");
            type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);

            // 仅生成 50 页（每号 1 页，未按一式两份出 100 页）：必须拦截移动并弹窗提示页数不符
            bool blocked = await presenter.SendToMonitorAsync();
            Assert.False(blocked);
            Assert.False(closeCalled);
            Assert.Single(alerts);
            Assert.Contains("页数不符", alerts[0].Title);
            Assert.Contains("预期 100 页（50 号 × 2 份）", alerts[0].Details);
            Assert.Contains("少 50 页", alerts[0].Details);
            Assert.True(File.Exists(pdfPath));
            Assert.False(File.Exists(Path.Combine(_monitorDir, Path.GetFileName(pdfPath))));

            // 补足为 100 页后再次点击保存并移动：核对通过并顺利送入监控目录
            pagesToSave = 100;
            bool ok = await presenter.SendToMonitorAsync();
            Assert.True(ok);
            Assert.True(closeCalled);
            Assert.Single(alerts);
            Assert.False(File.Exists(pdfPath));
            Assert.True(File.Exists(Path.Combine(_monitorDir, Path.GetFileName(pdfPath))));
        }

        [UIFact]
        public async Task SendToMonitorAsync_BlocksMultiPageEncodedPdfWhenPagesDifferFromFilenameQuantity()
        {
            AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);
            string pdfPath = Path.Combine(_sourceDir, "690 HYS000165 100张 YT-051 EF-082 YG-04621铭牌 已编码.pdf");
            WriteMultiPagePdf(pdfPath, 49f, 49f, 50, "25391270462100001", "25391270462100050");

            bool closeCalled = false;
            var alerts = new List<(string Title, string Details)>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                showFinishedSizeAlert: (title, _, details, expected, manualPages) =>
                {
                    alerts.Add((title, details));
                    return (false, expected, manualPages);
                },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) =>
                {
                    closeCalled = true;
                    return Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                },
                getMonitorDirectory: () => _monitorDir);

            await presenter.OpenPathAsync(pdfPath, 1);

            bool ok = await presenter.SendToMonitorAsync();
            Assert.False(ok);
            Assert.False(closeCalled);
            Assert.Single(alerts);
            Assert.Contains("页数不符", alerts[0].Title);
            Assert.Contains("预期 100 页（文件名数量）", alerts[0].Details);
            Assert.Contains("已保存 50 页", alerts[0].Details);
            Assert.True(File.Exists(pdfPath));
            Assert.False(File.Exists(Path.Combine(_monitorDir, Path.GetFileName(pdfPath))));
        }

        [UIFact]
        public async Task SendToMonitorAsync_AllowsSinglePageStaticPdfWithFilenameQuantity()
        {
            AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);
            string pdfPath = Path.Combine(_sourceDir, "690 HYS000165 100张 固定无流水号铭牌.pdf");
            WritePdf(pdfPath, 45f, 45f);

            var alerts = new List<string>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                showFinishedSizeAlert: (title, _, _, expected, manualPages) =>
                {
                    alerts.Add(title);
                    return (false, expected, manualPages);
                },
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                getMonitorDirectory: () => _monitorDir);

            await presenter.OpenPathAsync(pdfPath, 1);

            bool ok = await presenter.SendToMonitorAsync();
            Assert.True(ok);
            Assert.Empty(alerts);
            Assert.False(File.Exists(pdfPath));
            Assert.True(File.Exists(Path.Combine(_monitorDir, Path.GetFileName(pdfPath))));
        }

        private static void WritePdf(string path, float widthMm, float heightMm)
        {
            using var pdf = new PdfDocument(new PdfWriter(path));
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            var page = pdf.AddNewPage(new iText.Kernel.Geom.PageSize(200, 100));
            page.SetTrimBox(new PdfRectangle(0, 0, widthMm * 72 / 25.4f, heightMm * 72 / 25.4f));
            new PdfCanvas(page).BeginText().SetFontAndSize(font, 10).MoveText(20, 50).ShowText("TEST").EndText();
        }

        private static void WriteMultiPagePdf(string path, float widthMm, float heightMm, int pages, string firstText, string lastText)
        {
            float w = widthMm * 72 / 25.4f;
            float h = heightMm * 72 / 25.4f;
            using var pdf = new PdfDocument(new PdfWriter(path));
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            for (int i = 0; i < pages; i++)
            {
                var page = pdf.AddNewPage(new iText.Kernel.Geom.PageSize(w, h));
                page.SetTrimBox(new PdfRectangle(0, 0, w, h));
                if (i == 0 && !string.IsNullOrEmpty(firstText))
                    new PdfCanvas(page).BeginText().SetFontAndSize(font, 10).MoveText(10, 20).ShowText(firstText).EndText();
                else if (i == pages - 1 && !string.IsNullOrEmpty(lastText))
                    new PdfCanvas(page).BeginText().SetFontAndSize(font, 10).MoveText(10, 20).ShowText(lastText).EndText();
            }
        }
    }
}
