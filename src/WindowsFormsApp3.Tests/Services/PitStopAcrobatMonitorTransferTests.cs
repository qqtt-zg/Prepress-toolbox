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
            // Adobe Acrobat 在 Windows 下对局域网 UNC 路径常返回单斜杠 /主机名/共享名/...
            Assert.Equal(@"\\前台99\j\客户文件\2026-12-15\HYS002630 流水号贴纸.pdf",
                PitStopAcrobatMonitorTransferService.NormalizeAcrobatJsPath("/前台99/j/客户文件/2026-12-15/HYS002630 流水号贴纸.pdf"));
            Assert.Equal(@"\\192.168.1.99\share\订单.pdf",
                PitStopAcrobatMonitorTransferService.NormalizeAcrobatJsPath("/192.168.1.99/share/订单.pdf"));
            Assert.Equal(@"\\中\share\订单.pdf",
                PitStopAcrobatMonitorTransferService.NormalizeAcrobatJsPath("/中/share/订单.pdf"));
        }

        [Fact]
        public void ComputeSaveTimeoutMs_ScalesForLargeDocumentsAndClamps()
        {
            Assert.Equal(90000, PitStopAcrobatMonitorTransferService.ComputeSaveTimeoutMs(0));
            Assert.True(PitStopAcrobatMonitorTransferService.ComputeSaveTimeoutMs(100) >= 60000);
            Assert.Equal(165000, PitStopAcrobatMonitorTransferService.ComputeSaveTimeoutMs(3000));
            Assert.Equal(300000, PitStopAcrobatMonitorTransferService.ComputeSaveTimeoutMs(10000));
        }

        [Fact]
        public async Task RunOnStaThreadWithDynamicTimeout_ExtendsDeadlineAfterEnteringSavePhase()
        {
            // 1. 仍在连接阶段卡住时，按初始短超时快速返回（不误延长）
            string fastTimeout = await Task.Run(() =>
                PitStopAcrobatMonitorTransferService.RunOnStaThreadWithDynamicTimeout(
                    _ =>
                    {
                        Thread.Sleep(600);
                        return "DONE";
                    },
                    initialTimeoutMs: 120,
                    buildTimedOutFallback: c => c.EnteredSavePhase ? "SAVE_TIMEOUT" : "CONNECT_TIMEOUT"));
            Assert.Equal("CONNECT_TIMEOUT", fastTimeout);

            // 2. 定位成功进入保存阶段后，动态延长的超时足以等待大文件写盘完成
            string extendedOk = await Task.Run(() =>
                PitStopAcrobatMonitorTransferService.RunOnStaThreadWithDynamicTimeout(
                    controller =>
                    {
                        controller.EnterSavePhase(3000, 1200);
                        Thread.Sleep(350);
                        return "SAVED_3000P";
                    },
                    initialTimeoutMs: 120,
                    buildTimedOutFallback: c => c.EnteredSavePhase ? "SAVE_TIMEOUT" : "CONNECT_TIMEOUT"));
            Assert.Equal("SAVED_3000P", extendedOk);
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

        [Fact]
        public void SelectMatchingOpenDocumentIndex_NeverMatchesDifferentDirectorySameFileName()
        {
            var openDocs = new (string FullPath, string FileName)[]
            {
                (@"D:\其他目录\订单.pdf", "订单.pdf")
            };

            // 即使 Acrobat 中仅打开一个同名文件，且允许兜底，只要已读出不同目录路径就绝不能误选
            int idxFallbackAllowed = PitStopAcrobatMonitorTransferService.SelectMatchingOpenDocumentIndex(
                openDocs, @"D:\生产目录\订单.pdf", allowFileNameFallback: true, out bool unverified1);
            Assert.Equal(-1, idxFallbackAllowed);
            Assert.False(unverified1);

            int idxStrict = PitStopAcrobatMonitorTransferService.SelectMatchingOpenDocumentIndex(
                openDocs, @"D:\生产目录\订单.pdf", allowFileNameFallback: false, out bool unverified2);
            Assert.Equal(-1, idxStrict);
            Assert.False(unverified2);

            // 多个同名文件同时打开时，只精确命中完整路径一致的标签页
            var multiDocs = new (string FullPath, string FileName)[]
            {
                (null, "订单.pdf"),
                (@"D:\其他目录\订单.pdf", "订单.pdf"),
                (@"d:\生产目录\订单.pdf", "订单.pdf")
            };
            int exactIdx = PitStopAcrobatMonitorTransferService.SelectMatchingOpenDocumentIndex(
                multiDocs, @"D:\生产目录\订单.pdf", allowFileNameFallback: false, out _);
            Assert.Equal(2, exactIdx);

            // 无法读出路径的受保护同名文档：严格模式下不盲目命中，同时标记为未验证同名
            var unknownPathDocs = new (string FullPath, string FileName)[]
            {
                (null, "订单.pdf")
            };
            int unknownStrict = PitStopAcrobatMonitorTransferService.SelectMatchingOpenDocumentIndex(
                unknownPathDocs, @"D:\生产目录\订单.pdf", allowFileNameFallback: false, out bool unverified3);
            Assert.Equal(-1, unknownStrict);
            Assert.True(unverified3);
        }

        [Fact]
        public void ShouldBlockCloseForUnsavedState_ProtectsDirtyOrUnknownUnlessExplicitlyDiscarding()
        {
            // 默认安全模式：未保存或无法确认保存状态时必须拦住关闭
            Assert.True(PitStopAcrobatMonitorTransferService.ShouldBlockCloseForUnsavedState(
                discardUnsavedChanges: false, canReadNeedsSave: true, needsSave: true));
            Assert.True(PitStopAcrobatMonitorTransferService.ShouldBlockCloseForUnsavedState(
                discardUnsavedChanges: false, canReadNeedsSave: false, needsSave: false));

            // 已确认无未保存修改时放行
            Assert.False(PitStopAcrobatMonitorTransferService.ShouldBlockCloseForUnsavedState(
                discardUnsavedChanges: false, canReadNeedsSave: true, needsSave: false));

            // 仅恢复备份等明确放弃修改的场景允许直接关闭
            Assert.False(PitStopAcrobatMonitorTransferService.ShouldBlockCloseForUnsavedState(
                discardUnsavedChanges: true, canReadNeedsSave: true, needsSave: true));
            Assert.False(PitStopAcrobatMonitorTransferService.ShouldBlockCloseForUnsavedState(
                discardUnsavedChanges: true, canReadNeedsSave: false, needsSave: true));
        }

        [UIFact]
        public async Task DuplicateSavedPdfToCopiesAsync_SavesBeforeClosingAndAbortsOnSaveOrCloseFailure()
        {
            string pdfPath = Path.Combine(_sourceDir, "690 HYS000165 6张 补份防丢改测试.pdf");
            WriteMultiPagePdf(pdfPath, 49f, 49f, 3, "25391270462100001", "25391270462100003");

            var callOrder = new List<string>();
            bool failSave = true;
            bool failClose = false;

            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                _ => { },
                saveInAcrobat: _ =>
                {
                    callOrder.Add("save");
                    return failSave
                        ? new AcrobatDocActionResult { Success = false, DocumentWasOpen = true, Message = "Acrobat 自动保存失败，请先按 Ctrl+S 保存。" }
                        : new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                },
                closeInAcrobat: (_, _) =>
                {
                    callOrder.Add("close");
                    return Task.FromResult(failClose
                        ? new AcrobatDocActionResult { Success = false, DocumentWasOpen = true, Message = "Acrobat 中文档仍有未保存修改，已停止关闭。" }
                        : new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                },
                getMonitorDirectory: () => _monitorDir);

            await presenter.OpenPathAsync(pdfPath, 1);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
            type.GetField("_ocrSerial", flags).SetValue(presenter,
                "S.N:25391270462100001-25391270462100003\n尺寸：45*45MM，一式两份");
            type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);

            // 1. 保存失败：必须立即中止，绝不调用关闭，也不改写磁盘 PDF
            var saveFailedRes = await presenter.DuplicateSavedPdfToCopiesAsync(
                pdfPath, PdfSplitService.PageCopyPattern.ContinuousRepeat, PitStopDuplicatePostAction.KeepLocal);
            Assert.False(saveFailedRes.Success);
            Assert.Contains("Ctrl+S", saveFailedRes.Message);
            Assert.Equal(new[] { "save" }, callOrder.ToArray());
            Assert.Equal(3, PitStopFinishedSizeService.ReadSavedDocument(pdfPath, 1).TotalPages);

            // 2. 保存成功但关闭失败：必须立即中止，绝不强行覆盖磁盘 PDF
            callOrder.Clear();
            failSave = false;
            failClose = true;
            var closeFailedRes = await presenter.DuplicateSavedPdfToCopiesAsync(
                pdfPath, PdfSplitService.PageCopyPattern.ContinuousRepeat, PitStopDuplicatePostAction.KeepLocal);
            Assert.False(closeFailedRes.Success);
            Assert.Contains("未保存修改", closeFailedRes.Message);
            Assert.Equal(new[] { "save", "close" }, callOrder.ToArray());
            Assert.Equal(3, PitStopFinishedSizeService.ReadSavedDocument(pdfPath, 1).TotalPages);

            // 3. 保存与关闭均成功：先保存后关闭，正常补成 6 页并保留原地
            callOrder.Clear();
            failClose = false;
            var okRes = await presenter.DuplicateSavedPdfToCopiesAsync(
                pdfPath, PdfSplitService.PageCopyPattern.ContinuousRepeat, PitStopDuplicatePostAction.KeepLocal);
            Assert.True(okRes.Success, okRes.Message);
            Assert.Equal(new[] { "save", "close" }, callOrder.ToArray());
            Assert.Equal(6, PitStopFinishedSizeService.ReadSavedDocument(pdfPath, 1).TotalPages);
        }

        private sealed class FakeAcrobatJsObject
        {
            public string path { get; set; }
        }

        private sealed class ThrowingAcrobatJsObject
        {
            public string path => throw new InvalidOperationException("JS 不可用");
        }

        [Fact]
        public void TryReadAcrobatJsPath_ReadsPathPropertyViaInvokeMemberAndReportsErrors()
        {
            string raw = PitStopAcrobatMonitorTransferService.TryReadAcrobatJsPath(
                new FakeAcrobatJsObject { path = "/F/威立德12月/810 HYS001797 25张 铭牌.pdf" },
                out string okErr);
            Assert.Null(okErr);
            Assert.Equal("/F/威立德12月/810 HYS001797 25张 铭牌.pdf", raw);
            Assert.Equal(
                @"F:\威立德12月\810 HYS001797 25张 铭牌.pdf",
                PitStopAcrobatMonitorTransferService.NormalizeAcrobatJsPath(raw));

            string failed = PitStopAcrobatMonitorTransferService.TryReadAcrobatJsPath(
                new ThrowingAcrobatJsObject(),
                out string throwErr);
            Assert.Null(failed);
            Assert.Contains("InvalidOperationException", throwErr);

            Assert.Null(PitStopAcrobatMonitorTransferService.TryReadAcrobatJsPath(null, out string nullErr));
            Assert.Null(nullErr);
        }

        [UIFact]
        public async Task AutoDuplicateMissingCopies_ShowsButtonOnlyForMultiCopyAndDuplicatesWithoutPromptWhenEnabled()
        {
            var prevOptions = AppSettings.PitStopSerialOptions.Clone();
            try
            {
                // 先确保默认关闭，测试一式一份不显示按钮、一式两份显示按钮
                AppSettings.UpdatePitStopSerialOptions(o =>
                {
                    o.SendToMonitorCopy = false;
                    o.AutoDuplicateMissingCopies = false;
                    o.AutoDuplicateAlternatingCycle = false;
                });

                string pdfPath = Path.Combine(_sourceDir, "820 HYS001812 6张 自动补份直通测试.pdf");
                WriteMultiPagePdf(pdfPath, 49f, 49f, 3, "25391270462100001", "25391270462100003");

                int alertCount = 0;
                using var view = new PitStopSerialFloatingForm();
                using var presenter = new PitStopSerialPresenter(
                    view,
                    _ => { },
                    showFinishedSizeAlert: (_, _, _, _, _) =>
                    {
                        alertCount++;
                        return (false, null, null);
                    },
                    saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                    closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                    getMonitorDirectory: () => _monitorDir);

                await presenter.OpenPathAsync(pdfPath, 1);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(PitStopSerialPresenter);

                // 1) 一式一份：不显示「自动补份」按钮
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
                type.GetField("_ocrSerial", flags).SetValue(presenter,
                    "S.N:25391270462100001-25391270462100003\n尺寸：45*45MM，一式一份");
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);
                Assert.False(view.IsAutoDuplicateButtonVisible);

                // 2) 一式两份：显示「自动补份」按钮
                type.GetField("_ocrSerial", flags).SetValue(presenter,
                    "S.N:25391270462100001-25391270462100003\n尺寸：45*45MM，一式两份");
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);
                Assert.True(view.IsAutoDuplicateButtonVisible);
                Assert.False(view.IsAutoDuplicateEnabled);

                // 3) 开关关闭时点「保存并移至监控」：仍弹窗拦截、不补份、不移动
                bool blockedWhenOff = await presenter.SendToMonitorAsync();
                Assert.False(blockedWhenOff);
                Assert.True(alertCount > 0);
                Assert.True(File.Exists(pdfPath));
                Assert.Equal(3, PitStopFinishedSizeService.ReadSavedDocument(pdfPath, 1).TotalPages);

                // 4) 开启开关后再点「保存并移至监控」：0 弹窗，直接复制补成 6 页并移入监控目录
                alertCount = 0;
                AppSettings.UpdatePitStopSerialOptions(o => o.AutoDuplicateMissingCopies = true);
                type.GetMethod("SyncAutoDuplicateView", flags).Invoke(presenter, null);
                Assert.True(view.IsAutoDuplicateEnabled);

                bool autoPassed = await presenter.SendToMonitorAsync();
                Assert.True(autoPassed);
                Assert.Equal(0, alertCount);
                Assert.False(File.Exists(pdfPath));

                string movedPath = Path.Combine(_monitorDir, Path.GetFileName(pdfPath));
                Assert.True(File.Exists(movedPath));
                Assert.Equal(6, PitStopFinishedSizeService.ReadSavedDocument(movedPath, 1).TotalPages);
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o =>
                {
                    o.SendToMonitorCopy = prevOptions.SendToMonitorCopy;
                    o.AutoDuplicateMissingCopies = prevOptions.AutoDuplicateMissingCopies;
                    o.AutoDuplicateAlternatingCycle = prevOptions.AutoDuplicateAlternatingCycle;
                });
            }
        }

        [UIFact]
        public async Task CopyMode_WithAutoDuplicate_LeavesOriginalUntouchedAndOutputsDuplicatedCopyToMonitor()
        {
            var prevOptions = AppSettings.PitStopSerialOptions.Clone();
            try
            {
                AppSettings.UpdatePitStopSerialOptions(o =>
                {
                    o.SendToMonitorCopy = true;
                    o.AutoDuplicateMissingCopies = true;
                    o.AutoDuplicateAlternatingCycle = false;
                });

                // 原路径仅保存 1 页未编码原稿
                string origPath = Path.Combine(_sourceDir, "830 HYS002630 6张 复制不改原稿测试.pdf");
                WritePdf(origPath, 210f, 297f);
                byte[] origBytesBefore = File.ReadAllBytes(origPath);

                int saveInPlaceCalls = 0;
                int saveCopyCalls = 0;
                int closeCalls = 0;
                int alertCount = 0;

                using var view = new PitStopSerialFloatingForm();
                using var presenter = new PitStopSerialPresenter(
                    view,
                    _ => { },
                    showFinishedSizeAlert: (_, _, _, _, _) =>
                    {
                        alertCount++;
                        return (false, null, null);
                    },
                    saveInAcrobat: _ =>
                    {
                        saveInPlaceCalls++;
                        return new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                    },
                    closeInAcrobat: (_, _) =>
                    {
                        closeCalls++;
                        return Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                    },
                    getMonitorDirectory: () => _monitorDir,
                    saveCopyInAcrobat: (src, dst) =>
                    {
                        saveCopyCalls++;
                        // 模拟 Acrobat 内存中已通过 PitStop 编好 3 页单份成品（原路径仍保持 1 页原稿未动）
                        WriteMultiPagePdf(dst, 49f, 49f, 3, "463210301", "463210303");
                        return new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                    });

                await presenter.OpenPathAsync(origPath, 1);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(PitStopSerialPresenter);
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
                type.GetField("_ocrSerial", flags).SetValue(presenter,
                    "编辑内容：463210301-463210303\n尺寸：45*45MM，一式两份");
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);

                bool ok = await presenter.SendToMonitorAsync();
                Assert.True(ok);
                Assert.Equal(0, alertCount);
                Assert.Equal(0, saveInPlaceCalls);
                Assert.Equal(1, saveCopyCalls);
                Assert.Equal(1, closeCalls);

                // 1. 原路径文件必须 100% 字节级原封不动（未被 3 页或 6 页成品替换！）
                Assert.True(File.Exists(origPath));
                Assert.Equal(origBytesBefore, File.ReadAllBytes(origPath));

                // 2. 监控目录收到按原文件名命名的 6 页双份成品
                string monitorOut = Path.Combine(_monitorDir, Path.GetFileName(origPath));
                Assert.True(File.Exists(monitorOut));
                Assert.Equal(6, PitStopFinishedSizeService.ReadSavedDocument(monitorOut, 1).TotalPages);
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o =>
                {
                    o.SendToMonitorCopy = prevOptions.SendToMonitorCopy;
                    o.AutoDuplicateMissingCopies = prevOptions.AutoDuplicateMissingCopies;
                    o.AutoDuplicateAlternatingCycle = prevOptions.AutoDuplicateAlternatingCycle;
                });
            }
        }

        [UIFact]
        public async Task AutoDuplicateMissingCopies_WhenSizeAlsoMismatches_StillBlocksAndPrompts()
        {
            var prevOptions = AppSettings.PitStopSerialOptions.Clone();
            try
            {
                AppSettings.UpdatePitStopSerialOptions(o =>
                {
                    o.SendToMonitorCopy = false;
                    o.AutoDuplicateMissingCopies = true;
                    o.AutoDuplicateAlternatingCycle = false;
                });

                // 目标尺寸 45×45，但实际成品故意做成 80×50（同时存在尺寸不符与缺份）
                string pdfPath = Path.Combine(_sourceDir, "822 HYS001818 6张 尺寸错不自动放行.pdf");
                WriteMultiPagePdf(pdfPath, 80f, 50f, 3, "25391270462100001", "25391270462100003");

                int alertCount = 0;
                using var view = new PitStopSerialFloatingForm();
                using var presenter = new PitStopSerialPresenter(
                    view,
                    _ => { },
                    showFinishedSizeAlert: (_, _, _, _, _) =>
                    {
                        alertCount++;
                        return (false, null, null);
                    },
                    saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                    closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                    getMonitorDirectory: () => _monitorDir);

                await presenter.OpenPathAsync(pdfPath, 1);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(PitStopSerialPresenter);
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
                type.GetField("_ocrSerial", flags).SetValue(presenter,
                    "S.N:25391270462100001-25391270462100003\n尺寸：45*45MM，一式两份");
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);

                bool sent = await presenter.SendToMonitorAsync();
                Assert.False(sent);
                Assert.True(alertCount > 0);
                Assert.True(File.Exists(pdfPath));
                Assert.Equal(3, PitStopFinishedSizeService.ReadSavedDocument(pdfPath, 1).TotalPages);
                Assert.False(File.Exists(Path.Combine(_monitorDir, Path.GetFileName(pdfPath))));
            }
            finally
            {
                AppSettings.UpdatePitStopSerialOptions(o =>
                {
                    o.SendToMonitorCopy = prevOptions.SendToMonitorCopy;
                    o.AutoDuplicateMissingCopies = prevOptions.AutoDuplicateMissingCopies;
                    o.AutoDuplicateAlternatingCycle = prevOptions.AutoDuplicateAlternatingCycle;
                });
            }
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
