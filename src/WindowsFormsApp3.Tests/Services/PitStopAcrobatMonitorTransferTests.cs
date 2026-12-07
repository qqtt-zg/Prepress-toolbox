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

        private static void WritePdf(string path, float widthMm, float heightMm)
        {
            using var pdf = new PdfDocument(new PdfWriter(path));
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            var page = pdf.AddNewPage(new iText.Kernel.Geom.PageSize(200, 100));
            page.SetTrimBox(new PdfRectangle(0, 0, widthMm * 72 / 25.4f, heightMm * 72 / 25.4f));
            new PdfCanvas(page).BeginText().SetFontAndSize(font, 10).MoveText(20, 50).ShowText("TEST").EndText();
        }
    }
}
