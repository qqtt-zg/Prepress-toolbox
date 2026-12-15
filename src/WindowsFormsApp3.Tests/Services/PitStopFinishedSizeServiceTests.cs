using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;
using Xunit;
using PageSize = iText.Kernel.Geom.PageSize;
using PdfRectangle = iText.Kernel.Geom.Rectangle;

namespace WindowsFormsApp3.Tests.Services
{
    [Collection("AppSettingsSerial")]
    public sealed class PitStopFinishedSizeServiceTests
    {
        [Theory]
        [InlineData("一式一份，尺寸：28*5MM，白色贴纸", 28f, 5f)]
        [InlineData("铭牌尺寸：70×40mm，条码尺寸：30*8MM", 70f, 40f)]
        [InlineData("条码尺寸为：69*27MM，框内条码尺寸：62*18MM", 69f, 27f)]
        [InlineData("成品尺寸：２．８×０．５厘米", 28f, 5f)]
        [InlineData("外箱条码尺寸：62×17mm，一式一份，白色贴纸，\n条码尺寸：60×15mm，条码采用Code 39", 62f, 17f)]
        [InlineData("纸箱贴纸尺寸：80×30mm，条码尺寸：70×20mm", 80f, 30f)]
        [InlineData("外箱尺寸：510×430mm，条码贴纸尺寸：62×17mm", 62f, 17f)]
        public void ReadsLabeledSizeAndPrefersFinishedProduct(string text, float width, float height)
        {
            Assert.Equal(new SizeF(width, height), PitStopFinishedSizeService.FindExpectedSize(text.Split('\n')));
        }

        [Fact]
        public void AmbiguousOrUnqualifiedMeasurementsDoNotBecomeTargets()
        {
            Assert.Null(PitStopFinishedSizeService.FindExpectedSize(new[] { "尺寸：28*5MM", "尺寸：35*5MM" }));
            Assert.Null(PitStopFinishedSizeService.FindExpectedSize(new[] { "包材 28*5MM", "尺寸 28*5*2MM" }));
            Assert.Null(PitStopFinishedSizeService.MatchAllowedIncrease(SizeF.Empty, SizeF.Empty));
        }

        [Theory]
        [InlineData(28f, 5f, 0)]
        [InlineData(31f, 8f, 3)]
        [InlineData(32f, 9f, 4)]
        [InlineData(5.1f, 28.1f, 0)]
        [InlineData(8.1f, 31.1f, 3)]
        [InlineData(9f, 32f, 4)]
        [InlineData(28.12f, 5f, null)]
        [InlineData(31f, 9f, null)]
        [InlineData(32f, 8f, null)]
        [InlineData(29f, 6f, null)]
        [InlineData(33f, 10f, null)]
        public void MatchesOnlyTheOriginalAndTwoBleedSizes(float width, float height, int? increase)
        {
            Assert.Equal(increase,
                PitStopFinishedSizeService.MatchAllowedIncrease(new SizeF(28, 5), new SizeF(width, height)));
        }

        [Fact]
        public void ReadsExplicitTrimThenCropAndAppliesUserUnitAndRotation()
        {
            string path = TempPdf();
            try
            {
                using (var pdf = new PdfDocument(new PdfWriter(path)))
                {
                    var page = pdf.AddNewPage(new PageSize(200, 100));
                    page.SetCropBox(new PdfRectangle(3, 3, 100, 50));
                    page.SetTrimBox(new PdfRectangle(4, 4, 40, 5));
                    page.GetPdfObject().Put(PdfName.UserUnit, new PdfNumber(2));
                    page.SetRotation(90);
                    var cropped = pdf.AddNewPage(new PageSize(200, 100));
                    cropped.SetCropBox(new PdfRectangle(3, 3, 75, 20));
                    cropped.GetPdfObject().Remove(PdfName.TrimBox);
                    pdf.AddNewPage(new PageSize(200, 100)).SetTrimBox(new PdfRectangle(0, 0, 210, 100));
                }

                var saved = PitStopFinishedSizeService.ReadSavedDocument(path, 1);
                var trim = saved.PageSize;
                Assert.Equal(3, saved.TotalPages);
                Assert.Equal("TrimBox", trim.Box);
                Assert.InRange(trim.Millimeters.Width, 3.52f, 3.54f);
                Assert.InRange(trim.Millimeters.Height, 28.21f, 28.23f);
                Assert.Equal("CropBox", PitStopFinishedSizeService.ReadSavedDocument(path, 2).PageSize.Box);
                Assert.False(PitStopFinishedSizeService.ReadSavedDocument(path, 3).PageSize.IsValid);
                var pageRemoved = PitStopFinishedSizeService.ReadSavedDocument(path, 4);
                Assert.Equal(3, pageRemoved.TotalPages);
                Assert.False(pageRemoved.PageSize.IsValid);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [UIFact]
        public async Task SavedSizeUpdatesSilentlyAndOnlyAlertsWhenMismatched()
        {
            string original = TempPdf();
            string replacement = TempPdf();
            var alerts = new System.Collections.Generic.List<(string Title, string Banner, string Details)>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                showFinishedSizeAlert: (title, banner, details, expected, manualPages) =>
                {
                    alerts.Add((title, banner, details));
                    return (false, expected, manualPages);
                });
            // 主悬浮窗不再显示核对按钮
            Assert.Empty(view.Controls.Find("PitStopFinishedSize", true));

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            try
            {
                WritePage(original);
                await presenter.OpenPathAsync(original, 1);
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(28, 5));
                type.GetField("_manualSizeTarget", flags).SetValue(presenter, true);
                type.GetMethod("UpdateFinishedSizeStatus", flags).Invoke(presenter, null);
                type.GetMethod("UpdateWatchTimerState", flags).Invoke(presenter, null);
                Assert.Equal("尺寸待核", view.LastFinishedSizeLabel);
                Assert.Empty(alerts);

                view.Show();
                Assert.True(view.Visible && view.CanCheckFinishedSize);
                WritePage(replacement, 28, 5);
                File.Replace(replacement, original, null);
                await WaitForStatusAsync(view, "尺寸一致");
                Assert.Empty(alerts);
                view.Hide();

                foreach (var sample in new[] { (31f, 8f, "出血合格", 0), (32f, 9f, "出血合格", 0), (31f, 9f, "尺寸不符", 1) })
                {
                    WritePage(replacement, sample.Item1, sample.Item2);
                    File.Replace(replacement, original, null);
                    await presenter.RecheckSavedSizeAsync();
                    await presenter.RecheckSavedSizeAsync();
                    Assert.Equal(sample.Item3, view.LastFinishedSizeLabel);
                    Assert.Equal(sample.Item4, alerts.Count);
                }

                // 同一版本同一异常再次刷新不应重复弹窗骚扰
                await presenter.RecheckSavedSizeAsync(force: true);
                Assert.Single(alerts);
                Assert.Contains("尺寸不符", alerts[0].Title);
            }
            finally
            {
                File.Delete(original);
                File.Delete(replacement);
            }
        }

        [UIFact]
        public async Task SavedPageCountChecksSilentlyAndAlertsOnMismatchOnly()
        {
            string original = TempPdf();
            string replacement = TempPdf();
            var alerts = new System.Collections.Generic.List<(string Title, string Banner, string Details)>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                checkLinkedDocumentState: (_, _) => AcrobatLinkedDocState.Active,
                showFinishedSizeAlert: (title, banner, details, expected, manualPages) =>
                {
                    alerts.Add((title, banner, details));
                    return (false, expected, manualPages);
                });
            try
            {
                WritePage(original, serialText: "SERIAL: AA0051-AA0053");
                await presenter.OpenPathAsync(original, 1);
                Assert.Equal("页数待核", view.LastFinishedSizeLabel);
                Assert.Empty(alerts);
                view.Show();

                // 仅生成 2 页且末页尾码错误 -> 触发异常告警
                WritePage(replacement, pages: 2, firstPageText: "AA0051", lastPageText: "AA0052");
                File.Replace(replacement, original, null);
                await WaitForStatusAsync(view, "页数、首尾码不符");
                Assert.Single(alerts);
                Assert.Contains("页数、首尾码不符", alerts[0].Title);

                // 修正为 3 页且首尾码一致 -> 静默通过，不再触发新弹窗
                WritePage(replacement, pages: 3, firstPageText: "AA0051", lastPageText: "AA0053");
                File.Replace(replacement, original, null);
                await WaitForStatusAsync(view, "核对通过");
                Assert.Single(alerts);

                await presenter.OpenPathAsync(original, 1);
                Assert.Equal("核对通过", view.LastFinishedSizeLabel);

                WritePage(replacement, pages: 2);
                await presenter.OpenPathAsync(replacement, 1);
                Assert.Equal("尺寸待核", view.LastFinishedSizeLabel);
            }
            finally
            {
                File.Delete(original);
                File.Delete(replacement);
            }
        }

        [StaFact]
        public void PageCountOverrideWorksWithoutSettingDimensionsAndValidationPreservesSummary()
        {
            using var form = new PitStopFinishedSizeForm("页数 预期 48 页", expected: null, manualPages: null);
            var summary = Assert.Single(form.Controls.Find("PitStopSizeSummary", true));
            var error = Assert.Single(form.Controls.Find("PitStopSizeError", true));
            var pages = Assert.Single(form.Controls.Find("PitStopTargetPages", true));
            var apply = Assert.Single(form.Controls.Find("PitStopApplySize", true));
            var click = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);

            pages.Text = "0";
            click.Invoke(apply, new object[] { EventArgs.Empty });
            Assert.Equal(DialogResult.None, form.DialogResult);
            Assert.Contains("页数 预期 48 页", summary.Text);
            Assert.Contains("正整数", error.Text);

            pages.Text = "96";
            click.Invoke(apply, new object[] { EventArgs.Empty });
            Assert.Equal(DialogResult.OK, form.DialogResult);
            Assert.Equal(96, form.TargetPages);
            Assert.Null(form.Target);
        }

        [UIFact]
        public async Task SavedPagesMustMatchTotalCopiesUnlessManuallyOverridden()
        {
            string original = TempPdf();
            string replacement = TempPdf();
            var alerts = new System.Collections.Generic.List<string>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                checkLinkedDocumentState: (_, _) => AcrobatLinkedDocState.Active,
                showFinishedSizeAlert: (title, _, __, expected, manualPages) =>
                {
                    alerts.Add(title);
                    return (false, expected, manualPages);
                });
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            try
            {
                WritePage(original);
                await presenter.OpenPathAsync(original, 1);
                type.GetField("_ocrSerial", flags).SetValue(presenter, "SERIAL: AA0001-AA0060\n一式两份");
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);
                string Details() => (string)type.GetMethod("GetSavedPageCountDetails", flags, null,
                    new[] { typeof(bool?).MakeByRefType() }, null)
                    .Invoke(presenter, new object[] { null });
                Assert.Contains("预期 120 页（60 号 × 2 份）", Details());

                async Task SaveAsync(int pages, string firstText = "AA0001", string lastText = "AA0060")
                {
                    WritePage(replacement, pages: pages, firstPageText: firstText, lastPageText: lastText);
                    File.Replace(replacement, original, null);
                    await presenter.RecheckSavedSizeAsync();
                    await presenter.RecheckSavedSizeAsync();
                }

                await SaveAsync(120);
                Assert.Equal("核对通过", view.LastFinishedSizeLabel);
                Assert.Empty(alerts);
                Assert.Contains("一致", Details());
                await presenter.OpenPathAsync(original, 1);
                Assert.Contains("一致", Details());

                // 一式两份仅保存 60 页（每号 1 页）时，必须报页数不符并提醒
                await SaveAsync(60);
                Assert.Equal("页数不符", view.LastFinishedSizeLabel);
                Assert.Single(alerts);
                Assert.Contains("少 60 页", Details());
                Assert.Contains("未按一式2份", Details());

                await SaveAsync(119);
                Assert.Equal("页数不符", view.LastFinishedSizeLabel);
                Assert.Equal(2, alerts.Count);
                Assert.Contains("少 1 页", Details());

                // 人工显式覆盖目标页数为 60 页后，允许放行 60 页
                type.GetField("_manualTargetPages", flags).SetValue(presenter, 60);
                await SaveAsync(60);
                Assert.Equal("核对通过", view.LastFinishedSizeLabel);
                Assert.Equal(2, alerts.Count);
                Assert.Contains("预期 60 页（手动）", Details());

                type.GetField("_manualTargetPages", flags).SetValue(presenter, 120);
                await SaveAsync(60);
                Assert.Equal("页数不符", view.LastFinishedSizeLabel);
                Assert.Equal(3, alerts.Count);
                Assert.Contains("预期 120 页（手动）", Details());
            }
            finally
            {
                File.Delete(original);
                File.Delete(replacement);
            }
        }

        private static async Task WaitForStatusAsync(PitStopSerialFloatingForm view, string expected)
        {
            var deadline = DateTime.UtcNow.AddSeconds(4);
            while (view.LastFinishedSizeLabel != expected && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                await Task.Delay(25);
            }
            Assert.Equal(expected, view.LastFinishedSizeLabel);
        }

        [Fact]
        public void SerialBoundsVerificationDetectsMatchesMismatchesOutlinedAndBoundaryCollisions()
        {
            // 1. 正常匹配（含全角/空格差异）
            var ok = PitStopSavedPdfVerifyService.EvaluatePages(
                new[] { "S/N： AA0001" }, new[] { "S/N:AA0050" }, 50, "S/N:AA0001", "S/N:AA0050");
            Assert.True(ok.Matches);
            Assert.Equal("首尾一致", ok.Badge);

            // 2. 边界防误判：AA00010 不应算匹配 AA0001
            var boundaryFail = PitStopSavedPdfVerifyService.EvaluatePages(
                new[] { "AA00010" }, new[] { "AA0050" }, 50, "AA0001", "AA0050");
            Assert.False(boundaryFail.Matches);
            Assert.Equal("首码不符", boundaryFail.Badge);

            // 3. 尾码偏移错 1
            var tailFail = PitStopSavedPdfVerifyService.EvaluatePages(
                new[] { "AA0001" }, new[] { "AA0049" }, 50, "AA0001", "AA0050");
            Assert.False(tailFail.Matches);
            Assert.Equal("尾码不符", tailFail.Badge);

            // 4. 文字已转曲（无文字层）-> 默认提醒人工复核
            var outlined = PitStopSavedPdfVerifyService.EvaluatePages(
                Array.Empty<string>(), Array.Empty<string>(), 50, "AA0001", "AA0050");
            Assert.False(outlined.Matches);
            Assert.True(outlined.IsLikelyOutlined);
            Assert.Equal("未读到文字", outlined.Badge);

            // 5. 第 1 页残留原稿起止说明（同时包含首码与尾码）-> 判不符
            var staleRange = PitStopSavedPdfVerifyService.EvaluatePages(
                new[] { "更改内容：AA0001-AA0050" }, new[] { "AA0050" }, 50, "AA0001", "AA0050");
            Assert.False(staleRange.Matches);
            Assert.True(staleRange.FirstPageContainsLast);
        }

        [Fact]
        public void SerialBoundsVerificationDetectsMissingPrefixSeparately()
        {
            // 1. 成品页仅剩裸码、丢掉 S/N: 前缀 -> 精准诊断为“缺少前缀”
            var missingBoth = PitStopSavedPdfVerifyService.EvaluatePages(
                new[] { "GWMB10002BXII4666V1" },
                new[] { "GWMB10002BXII4715V1" },
                50,
                "S/N: GWMB10002BXII4666V1",
                "S/N: GWMB10002BXII4715V1");
            Assert.False(missingBoth.Matches);
            Assert.Equal("缺少前缀", missingBoth.Badge);
            Assert.True(missingBoth.FirstPageMissingPrefix);
            Assert.True(missingBoth.LastPageMissingPrefix);
            Assert.Contains("缺少前缀 S/N:", missingBoth.Detail);

            // 2. 仅末页丢失前缀
            var missingLast = PitStopSavedPdfVerifyService.EvaluatePages(
                new[] { "S/N:GWMB10002BXII4666V1" },
                new[] { "GWMB10002BXII4715V1" },
                50,
                "S/N: GWMB10002BXII4666V1",
                "S/N: GWMB10002BXII4715V1");
            Assert.False(missingLast.Matches);
            Assert.Equal("缺少前缀", missingLast.Badge);
            Assert.False(missingLast.FirstPageMissingPrefix);
            Assert.True(missingLast.LastPageMissingPrefix);

            // 3. 首末反了时不应误判为“仅缺前缀”
            var swapped = PitStopSavedPdfVerifyService.EvaluatePages(
                new[] { "GWMB10002BXII4715V1" },
                new[] { "GWMB10002BXII4666V1" },
                50,
                "S/N: GWMB10002BXII4666V1",
                "S/N: GWMB10002BXII4715V1");
            Assert.False(swapped.Matches);
            Assert.NotEqual("缺少前缀", swapped.Badge);
            Assert.False(swapped.FirstPageMissingPrefix);
            Assert.False(swapped.LastPageMissingPrefix);
        }

        [UIFact]
        public async Task BackupIsCreatedOnFirstReadRestoredOnErrorAndCleanedImmediatelyWhenAllPass()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "PitStop-backup-test-" + Guid.NewGuid().ToString("N"));
            string backupDir = Path.Combine(tempRoot, "backups");
            string logDir = Path.Combine(tempRoot, "logs");
            string original = Path.Combine(tempRoot, "276 铭牌.pdf");
            string replacement = Path.Combine(tempRoot, "temp-replace.pdf");
            Directory.CreateDirectory(tempRoot);

            var backupService = new PitStopBackupService(backupDir, logDir);
            var alerts = new System.Collections.Generic.List<string>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                checkLinkedDocumentState: (_, _) => AcrobatLinkedDocState.Active,
                showFinishedSizeAlert: (title, _, __, expected, manualPages) =>
                {
                    alerts.Add(title);
                    return (false, expected, manualPages);
                },
                backupService: backupService);

            try
            {
                WritePage(original, widthMm: 28, heightMm: 5, pages: 1, serialText: "SERIAL: AA0051-AA0053");
                byte[] originalBytes = File.ReadAllBytes(original);

                await presenter.OpenPathAsync(original, 1);
                string backupPath = presenter.CurrentBackupPath;
                Assert.False(string.IsNullOrEmpty(backupPath));
                Assert.True(File.Exists(backupPath));
                Assert.StartsWith("[原稿备份]_", Path.GetFileName(backupPath));

                // 模拟保存出一个尾码错误的 3 页文件 -> 触发告警且保留原稿备份
                WritePage(replacement, widthMm: 28, heightMm: 5, pages: 3, firstPageText: "AA0051", lastPageText: "AA0052");
                File.Replace(replacement, original, null);
                await presenter.RecheckSavedSizeAsync();
                await presenter.RecheckSavedSizeAsync();
                Assert.Single(alerts);
                Assert.Contains("尾码不符", alerts[0]);
                Assert.True(File.Exists(backupPath));

                // 1) 若目标文件被独占锁定 -> 替换失败且备份不丢失
                using (var lockStream = new FileStream(original, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var lockedOutcome = presenter.RestoreFromOriginalBackup(original);
                    Assert.False(lockedOutcome.Success);
                    Assert.Contains("占用", lockedOutcome.Message);
                    Assert.True(File.Exists(backupPath));
                }

                // 2) 解锁后用备份替换原文件 -> 文件内容完整恢复为最初原稿
                var restoreOutcome = presenter.RestoreFromOriginalBackup(original);
                Assert.True(restoreOutcome.Success);
                Assert.Equal(originalBytes, File.ReadAllBytes(original));
                Assert.True(File.Exists(backupPath)); // 撤回后仍保留备份以便下一轮修改

                // 3) 导出人工审核异议调试日志 -> 生成完整 JSON
                var logOutcome = presenter.ExportVerificationDisputeLog(
                    "尾码其实正确，怀疑字体编码问题", "测试标题", "测试横幅", "测试摘要", true, true, false);
                Assert.True(logOutcome.Success);
                Assert.True(File.Exists(logOutcome.LogPath));
                string logJson = File.ReadAllText(logOutcome.LogPath);
                Assert.Contains("尾码其实正确", logJson);
                Assert.Contains("AA0051", logJson);
                Assert.Contains("AA0053", logJson);

                // 4) 最终保存正确版本（3 页且首尾码正确）-> 全部核对通过，备份文件立即被清理！
                WritePage(replacement, widthMm: 28, heightMm: 5, pages: 3, firstPageText: "AA0051", lastPageText: "AA0053");
                File.Replace(replacement, original, null);
                await presenter.RecheckSavedSizeAsync();
                await presenter.RecheckSavedSizeAsync();
                Assert.Equal("核对通过", view.LastFinishedSizeLabel);
                Assert.Single(alerts);
                Assert.Null(presenter.CurrentBackupPath);
                Assert.False(File.Exists(backupPath));
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [StaFact]
        public void SchemeAAlertDialogKeepsOpenWithoutTopMostOnReviewClosesOnRestoreAndExportsDisputeLog()
        {
            string tempBackup = Path.Combine(Path.GetTempPath(), "PitStop-alert-bk-" + Guid.NewGuid().ToString("N") + ".pdf");
            File.WriteAllText(tempBackup, "dummy");
            bool openedModified = false;
            bool openedBoth = false;
            string capturedNote = null;
            var click = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                var context = new PitStopVerificationAlertContext
                {
                    Title = "PitStop 核对异常 - 尾码不符",
                    Banner = "检测到已保存 PDF 尾码不符，请核对！",
                    FileName = "276 铭牌.pdf",
                    ModifiedPdfPath = tempBackup,
                    BackupPdfPath = tempBackup,
                    CheckItems = new[]
                    {
                        new PitStopCheckItemResult { Name = "成品尺寸", Badge = "尺寸一致", Detail = "70×40 mm", Matches = true },
                        new PitStopCheckItemResult { Name = "文档页数", Badge = "页数一致", Detail = "45 页", Matches = true },
                        new PitStopCheckItemResult { Name = "首尾流水号", Badge = "尾码不符", Detail = "尾码错 1", Matches = false }
                    },
                    OpenModified = () => { openedModified = true; return (true, null); },
                    OpenBoth = () => { openedBoth = true; return (true, null); },
                    RestoreBackup = () => (true, "ok"),
                    ExportDisputeLog = note => { capturedNote = note; return (true, tempBackup, "ok"); }
                };

                using var form = new PitStopFinishedSizeForm(context);
                form.Show();
                Assert.True(form.TopMost);

                // 点「打开修改后文件」：不关闭窗口，但自动取消置顶不挡 Acrobat
                click.Invoke(Assert.Single(form.Controls.Find("PitStopOpenModified", true)), new object[] { EventArgs.Empty });
                Assert.True(openedModified);
                Assert.True(form.Visible);
                Assert.False(form.TopMost);

                // 点「打开两者人工审核」：仍不关闭
                click.Invoke(Assert.Single(form.Controls.Find("PitStopOpenBoth", true)), new object[] { EventArgs.Empty });
                Assert.True(openedBoth);
                Assert.True(form.Visible);

                // 展开并点击「生成调试日志」
                click.Invoke(Assert.Single(form.Controls.Find("PitStopDisputeLogToggle", true)), new object[] { EventArgs.Empty });
                Assert.Single(form.Controls.Find("PitStopDisputeNote", true)).Text = "字体已转曲但人工确认无误";
                click.Invoke(Assert.Single(form.Controls.Find("PitStopExportDisputeLog", true)), new object[] { EventArgs.Empty });
                Assert.Equal("字体已转曲但人工确认无误", capturedNote);

                // 点「用备份替换原文件」-> 展开确认条 -> 校验红色「确认替换」按钮文字高对比纯白且宽度充足 -> 点「确认替换」自动关闭弹窗
                click.Invoke(Assert.Single(form.Controls.Find("PitStopRestoreBackup", true)), new object[] { EventArgs.Empty });
                var confirmBtn = Assert.IsType<AntdUI.Button>(Assert.Single(form.Controls.Find("PitStopConfirmRestore", true)));
                Assert.Equal(Color.White, confirmBtn.ForeColor);
                Assert.Equal("确认替换", confirmBtn.Text);
                Assert.True(confirmBtn.Width >= 90);
                click.Invoke(confirmBtn, new object[] { EventArgs.Empty });
                Assert.True(form.RestoredFromBackup);
                Assert.False(form.Visible);
            }
            finally
            {
                try { if (File.Exists(tempBackup)) File.Delete(tempBackup); } catch { }
            }
        }

        [UIFact]
        public async Task RestoreFromOriginalBackupAsyncAutoClosesAcrobatRestoresAndReopens()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "PitStop-auto-restore-" + Guid.NewGuid().ToString("N"));
            string backupDir = Path.Combine(tempRoot, "backups");
            string logDir = Path.Combine(tempRoot, "logs");
            string original = Path.Combine(tempRoot, "48号_一式两份.pdf");
            string replacement = Path.Combine(tempRoot, "bad-edit.pdf");
            Directory.CreateDirectory(tempRoot);

            FileStream simulatedAcrobatLock = null;
            bool closeCalled = false;
            string reopenedPath = null;
            var backupService = new PitStopBackupService(backupDir, logDir);
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                backupService: backupService,
                openDroppedFile: p => reopenedPath = p,
                closeInAcrobat: (p, _) =>
                {
                    closeCalled = true;
                    // 模拟 Acrobat 关闭标签页并释放文件锁
                    simulatedAcrobatLock?.Dispose();
                    simulatedAcrobatLock = null;
                    return Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                });

            try
            {
                WritePage(original, widthMm: 69, heightMm: 27, pages: 1, serialText: "SERIAL: AA0001-AA0003");
                byte[] originalBytes = File.ReadAllBytes(original);
                await presenter.OpenPathAsync(original, 1);

                // 模拟保存了一份页数错误的成品，并由 Acrobat 持续占用该文件
                WritePage(replacement, widthMm: 69, heightMm: 27, pages: 2, firstPageText: "AA0001", lastPageText: "AA0002");
                File.Replace(replacement, original, null);
                simulatedAcrobatLock = new FileStream(original, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

                var outcome = await presenter.RestoreFromOriginalBackupAsync(original);
                Assert.True(outcome.Success, outcome.Message);
                Assert.True(closeCalled);
                Assert.Equal(original, reopenedPath);
                Assert.Equal(originalBytes, File.ReadAllBytes(original));
            }
            finally
            {
                simulatedAcrobatLock?.Dispose();
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [UIFact]
        public async Task AlertPopupAndBackupStayAliveWhenUserClosesPdfInAcrobatDuringAlert()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "PitStop-alert-stay-" + Guid.NewGuid().ToString("N"));
            string backupDir = Path.Combine(tempRoot, "backups");
            string logDir = Path.Combine(tempRoot, "logs");
            string original = Path.Combine(tempRoot, "弹窗保活测试.pdf");
            string replacement = Path.Combine(tempRoot, "bad-pages.pdf");
            Directory.CreateDirectory(tempRoot);

            var backupService = new PitStopBackupService(backupDir, logDir);
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                backupService: backupService,
                openDroppedFile: _ => { },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = false }));

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            try
            {
                view.Show();
                WritePage(original, widthMm: 28, heightMm: 5, pages: 1, serialText: "SERIAL: AA0001-AA0003");
                byte[] originalBytes = File.ReadAllBytes(original);
                await presenter.OpenPathAsync(original, 1);
                string backupPath = presenter.CurrentBackupPath;
                Assert.True(File.Exists(backupPath));

                // 模拟保存为 2 页触发真实异常弹窗
                WritePage(replacement, widthMm: 28, heightMm: 5, pages: 2, firstPageText: "AA0001", lastPageText: "AA0003");
                File.Replace(replacement, original, null);
                await presenter.RecheckSavedSizeAsync();
                await presenter.RecheckSavedSizeAsync();

                var alertForm = (PitStopFinishedSizeForm)type.GetField("_activeFinishedSizeAlert", flags).GetValue(presenter);
                Assert.NotNull(alertForm);
                Assert.True(alertForm.Visible && !alertForm.IsDisposed);

                // 模拟用户在 Acrobat 手动关闭该 PDF（连续两次未打开 + 联动状态 Closed/SwitchedOrSavedAs）
                var applyExternal = type.GetMethod("ApplyExternalOpenCheckResult", flags);
                var applyLinked = type.GetMethod("ApplyLinkedDocumentState", flags);
                Assert.True((bool)applyExternal.Invoke(presenter, new object[] { (bool?)false, false, true }));
                Assert.True((bool)applyExternal.Invoke(presenter, new object[] { (bool?)false, false, true }));
                Assert.True((bool)applyLinked.Invoke(presenter, new object[] { AcrobatLinkedDocState.Closed }));
                Assert.True((bool)applyLinked.Invoke(presenter, new object[] { AcrobatLinkedDocState.SwitchedOrSavedAs }));

                // 弹窗和原稿备份必须都完整保留，绝不能自动消失或删备份！
                Assert.False(alertForm.IsDisposed);
                Assert.True(alertForm.Visible);
                Assert.True(File.Exists(backupPath));
                var statusText = Assert.Single(alertForm.Controls.Find("PitStopAlertStatusText", true));
                Assert.Contains("已检测到 PDF 在 Acrobat 中关闭", statusText.Text);

                // 随后直接点「用备份替换原文件」->「确认替换」能够正常完成还原
                var restoreOutcome = await presenter.RestoreFromOriginalBackupAsync(original);
                Assert.True(restoreOutcome.Success, restoreOutcome.Message);
                Assert.Equal(originalBytes, File.ReadAllBytes(original));
            }
            finally
            {
                view.Hide();
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [Fact]
        public void ClassifyPageMismatchAccuratelyDistinguishesMissingCopiesVsMissingCodes()
        {
            // 1. 仅未按一式2份（50页且第2页非重复页、首尾码一致）-> 允许一键补双份
            var missingCopiesOnly = PitStopSerialPresenter.ClassifyPageMismatch(
                100, 50, isManualTarget: false, (50, 2),
                new PitStopSerialBoundsCheckResult
                {
                    Matches = true,
                    FirstPageFoundFirst = true,
                    LastPageFoundLast = true,
                    CheckedSecondPage = true,
                    SecondPageContainsFirst = false
                });
            Assert.Equal(PitStopSerialPresenter.PitStopPageMismatchKind.MissingCopiesOnly, missingCopiesOnly.Kind);
            Assert.Equal("未按一式2份", missingCopiesOnly.Badge);
            Assert.True(missingCopiesOnly.CanAutoDuplicate);

            // 2. 同样 50 页，但第 1/2 页同号且末页不到尾码 -> 实为少码约 25 号，禁止补双份
            var missingCodesHalf = PitStopSerialPresenter.ClassifyPageMismatch(
                100, 50, isManualTarget: false, (50, 2),
                new PitStopSerialBoundsCheckResult
                {
                    Matches = false,
                    FirstPageFoundFirst = true,
                    LastPageFoundLast = false,
                    CheckedSecondPage = true,
                    SecondPageContainsFirst = true
                });
            Assert.Equal(PitStopSerialPresenter.PitStopPageMismatchKind.MissingCodes, missingCodesHalf.Kind);
            Assert.Equal("少码（缺25号）", missingCodesHalf.Badge);
            Assert.False(missingCodesHalf.CanAutoDuplicate);

            // 3. 48 页且第 1/2 页不同号、末页不到尾码 -> 既少码又未双份，禁止补双份
            var bothWrong = PitStopSerialPresenter.ClassifyPageMismatch(
                100, 48, isManualTarget: false, (50, 2),
                new PitStopSerialBoundsCheckResult
                {
                    Matches = false,
                    FirstPageFoundFirst = true,
                    LastPageFoundLast = false,
                    CheckedSecondPage = true,
                    SecondPageContainsFirst = false
                });
            Assert.Equal(PitStopSerialPresenter.PitStopPageMismatchKind.MissingCodesAndCopies, bothWrong.Kind);
            Assert.Equal("少码且未双份", bothWrong.Badge);
            Assert.False(bothWrong.CanAutoDuplicate);

            // 4. 96 页且第 1/2 页同号 -> 已双份但少 2 号（4 页）
            var missingTwoCodes = PitStopSerialPresenter.ClassifyPageMismatch(
                100, 96, isManualTarget: false, (50, 2),
                new PitStopSerialBoundsCheckResult
                {
                    Matches = false,
                    FirstPageFoundFirst = true,
                    LastPageFoundLast = false,
                    CheckedSecondPage = true,
                    SecondPageContainsFirst = true
                });
            Assert.Equal(PitStopSerialPresenter.PitStopPageMismatchKind.MissingCodes, missingTwoCodes.Kind);
            Assert.Equal("少码（缺2号）", missingTwoCodes.Badge);
            Assert.False(missingTwoCodes.CanAutoDuplicate);

            // 5. 一式一份 48/50 页且末页未到尾码 -> 少码（少2页）
            var singleMissing = PitStopSerialPresenter.ClassifyPageMismatch(
                50, 48, isManualTarget: false, (50, 1),
                new PitStopSerialBoundsCheckResult
                {
                    Matches = false,
                    FirstPageFoundFirst = true,
                    LastPageFoundLast = false
                });
            Assert.Equal(PitStopSerialPresenter.PitStopPageMismatchKind.MissingCodes, singleMissing.Kind);
            Assert.Equal("少码（少2页）", singleMissing.Badge);
            Assert.False(singleMissing.CanAutoDuplicate);
        }

        [UIFact]
        public async Task SchemeAAlertCardAutoDuplicatesSingleCopyPdfWithoutReopeningAcrobat()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "PitStop-auto-dup-" + Guid.NewGuid().ToString("N"));
            string backupDir = Path.Combine(tempRoot, "backups");
            string logDir = Path.Combine(tempRoot, "logs");
            string pdfPath = Path.Combine(tempRoot, "690 HYS000165 6张 一式两份.pdf");
            string replacement = Path.Combine(tempRoot, "single-copy-3p.pdf");
            Directory.CreateDirectory(tempRoot);

            bool reopenCalled = false;
            bool closeCalled = false;
            var backupService = new PitStopBackupService(backupDir, logDir);
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                backupService: backupService,
                openDroppedFile: _ => reopenCalled = true,
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) =>
                {
                    closeCalled = true;
                    return Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true });
                });

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            try
            {
                view.Show();
                WritePage(pdfPath, widthMm: 45, heightMm: 45, pages: 1, serialText: "S.N:25391270462100001-25391270462100003");
                await presenter.OpenPathAsync(pdfPath, 1);
                type.GetField("_ocrSerial", flags).SetValue(presenter,
                    "S.N:25391270462100001-25391270462100003\n尺寸：45*45MM，一式两份");
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);

                // 模拟保存出一个 3 页（00001 / 00002 / 00003，未按一式两份）的文件
                WriteNumberedPages(replacement, 49f, 49f, new[]
                {
                    "25391270462100001",
                    "25391270462100002",
                    "25391270462100003"
                });
                File.Replace(replacement, pdfPath, null);
                await presenter.RecheckSavedSizeAsync();
                await presenter.RecheckSavedSizeAsync();

                var alertForm = (PitStopFinishedSizeForm)type.GetField("_activeFinishedSizeAlert", flags).GetValue(presenter);
                Assert.NotNull(alertForm);
                Assert.True(alertForm.Visible);
                // 方案 A 翡翠绿快捷修复横条必须出现，并展示「保留原地 / 移至监控 / 复制到监控」
                var dupCard = Assert.Single(alertForm.Controls.Find("PitStopAutoDuplicateCard", true));
                Assert.NotNull(dupCard);
                var keepBtn = Assert.IsType<Button>(Assert.Single(alertForm.Controls.Find("PitStopDupPostKeepLocal", true)));
                var moveBtn = Assert.IsType<Button>(Assert.Single(alertForm.Controls.Find("PitStopDupPostMoveMonitor", true)));
                var copyBtn = Assert.IsType<Button>(Assert.Single(alertForm.Controls.Find("PitStopDupPostCopyMonitor", true)));
                Assert.Equal(Color.FromArgb(21, 128, 61), keepBtn.BackColor);
                Assert.Equal(Color.White, keepBtn.ForeColor);
                Assert.Equal(Color.White, moveBtn.BackColor);
                Assert.Equal(Color.White, copyBtn.BackColor);
                var runBtn = Assert.IsType<AntdUI.Button>(Assert.Single(alertForm.Controls.Find("PitStopRunAutoDuplicate", true)));
                Assert.Equal("补成6页并保留原地", runBtn.Text);

                // 默认应为 112233 同号连出 + 保留原地
                var click = typeof(Control).GetMethod("OnClick", flags);
                click.Invoke(runBtn, new object[] { EventArgs.Empty });

                var deadline = DateTime.UtcNow.AddSeconds(6);
                while (!alertForm.IsDisposed && DateTime.UtcNow < deadline)
                {
                    Application.DoEvents();
                    await Task.Delay(25);
                }

                Assert.True(closeCalled);
                Assert.False(reopenCalled); // 按偏好：补完不重开 Acrobat
                Assert.True(File.Exists(pdfPath));
                Assert.Equal(6, PitStopFinishedSizeService.ReadSavedDocument(pdfPath, 1).TotalPages);
                // 保留原地且 Acrobat 已关闭后，助手文档信息与原稿备份必须同步清空
                Assert.Null(type.GetField("_page", flags).GetValue(presenter));
                Assert.Null(type.GetField("_path", flags).GetValue(presenter));
                Assert.False(view.CanCheckFinishedSize);
                var statusLabel = Assert.Single(view.Controls.Find("PitStopStatus", true));
                Assert.Contains("旧数据已清空", statusLabel.Text);
                // 验证 112233 页序：第1、2页均为 00001，第3、4页均为 00002，第5、6页均为 00003
                Assert.Contains("25391270462100001", PdfRegionTextExtractor.Read(pdfPath, 1).Lines[0].Text);
                Assert.Contains("25391270462100001", PdfRegionTextExtractor.Read(pdfPath, 2).Lines[0].Text);
                Assert.Contains("25391270462100002", PdfRegionTextExtractor.Read(pdfPath, 3).Lines[0].Text);
                Assert.Contains("25391270462100003", PdfRegionTextExtractor.Read(pdfPath, 6).Lines[0].Text);

                // 重新打开稿件，验证当第 1/2 页同号但少码时不出现一键补双份横条
                WritePage(pdfPath, widthMm: 45, heightMm: 45, pages: 1, serialText: "S.N:25391270462100001-25391270462100003");
                await presenter.OpenPathAsync(pdfPath, 1);
                type.GetField("_ocrSerial", flags).SetValue(presenter,
                    "S.N:25391270462100001-25391270462100003\n尺寸：45*45MM，一式两份");
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);

                WriteNumberedPages(replacement, 49f, 49f, new[]
                {
                    "25391270462100001",
                    "25391270462100001",
                    "25391270462100002"
                });
                File.Replace(replacement, pdfPath, null);
                File.SetLastWriteTimeUtc(pdfPath, DateTime.UtcNow.AddSeconds(3));
                await presenter.RecheckSavedSizeAsync(force: true);
                var alert2 = (PitStopFinishedSizeForm)type.GetField("_activeFinishedSizeAlert", flags).GetValue(presenter);
                Assert.NotNull(alert2);
                Assert.Empty(alert2.Controls.Find("PitStopAutoDuplicateCard", true));
            }
            finally
            {
                view.Hide();
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [UIFact]
        public async Task SendToMonitorInterceptAlertDefaultsToTransferAndClearsHelperAfterMoveOrCopy()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "PitStop-dup-transfer-" + Guid.NewGuid().ToString("N"));
            string sourceDir = Path.Combine(tempRoot, "source");
            string monitorDir = Path.Combine(tempRoot, "monitor");
            string backupDir = Path.Combine(tempRoot, "backups");
            string logDir = Path.Combine(tempRoot, "logs");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(monitorDir);

            string pdfMove = Path.Combine(sourceDir, "690 HYS000165 6张 移动测试.pdf");
            string pdfCopy = Path.Combine(sourceDir, "690 HYS000165 6张 复制测试.pdf");
            bool origCopyPref = WindowsFormsApp3.Utils.AppSettings.PitStopSerialOptions.SendToMonitorCopy;
            WindowsFormsApp3.Utils.AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = false);

            var backupService = new PitStopBackupService(backupDir, logDir);
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                backupService: backupService,
                saveInAcrobat: _ => new AcrobatDocActionResult { Success = true, DocumentWasOpen = true },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                getMonitorDirectory: () => monitorDir);

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            var click = typeof(Control).GetMethod("OnClick", flags);
            try
            {
                view.Show();

                // 1) 点「保存并移动至监控」触发拦截弹窗 -> 默认选中「移至监控」 -> 一键补齐并移至监控、删除原文件并清空助手
                WritePage(pdfMove, widthMm: 45, heightMm: 45, pages: 1, serialText: "S.N:25391270462100001-25391270462100003");
                await presenter.OpenPathAsync(pdfMove, 1);
                type.GetField("_ocrSerial", flags).SetValue(presenter,
                    "S.N:25391270462100001-25391270462100003\n尺寸：45*45MM，一式两份");
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);
                WriteNumberedPages(pdfMove, 49f, 49f, new[] { "25391270462100001", "25391270462100002", "25391270462100003" });

                bool blockedMove = await presenter.SendToMonitorAsync();
                Assert.False(blockedMove);
                var alertMove = (PitStopFinishedSizeForm)type.GetField("_activeFinishedSizeAlert", flags).GetValue(presenter);
                Assert.NotNull(alertMove);
                var moveRunBtn = Assert.IsType<AntdUI.Button>(Assert.Single(alertMove.Controls.Find("PitStopRunAutoDuplicate", true)));
                Assert.Equal("补成6页并移至监控", moveRunBtn.Text);
                click.Invoke(moveRunBtn, new object[] { EventArgs.Empty });

                var deadline1 = DateTime.UtcNow.AddSeconds(6);
                while (!alertMove.IsDisposed && DateTime.UtcNow < deadline1)
                {
                    Application.DoEvents();
                    await Task.Delay(25);
                }

                string movedTarget = Path.Combine(monitorDir, Path.GetFileName(pdfMove));
                Assert.False(File.Exists(pdfMove));
                Assert.True(File.Exists(movedTarget));
                Assert.Equal(6, PitStopFinishedSizeService.ReadSavedDocument(movedTarget, 1).TotalPages);
                Assert.Null(type.GetField("_page", flags).GetValue(presenter));
                Assert.False(view.CanCheckFinishedSize);

                // 2) 在弹窗里手动切换到「复制到监控」-> 补齐并复制到监控、保留本地 6 页文件并清空助手
                WritePage(pdfCopy, widthMm: 45, heightMm: 45, pages: 1, serialText: "S.N:25391270462100001-25391270462100003");
                await presenter.OpenPathAsync(pdfCopy, 1);
                type.GetField("_ocrSerial", flags).SetValue(presenter,
                    "S.N:25391270462100001-25391270462100003\n尺寸：45*45MM，一式两份");
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(45f, 45f));
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);
                WriteNumberedPages(pdfCopy, 49f, 49f, new[] { "25391270462100001", "25391270462100002", "25391270462100003" });

                bool blockedCopy = await presenter.SendToMonitorAsync();
                Assert.False(blockedCopy);
                var alertCopy = (PitStopFinishedSizeForm)type.GetField("_activeFinishedSizeAlert", flags).GetValue(presenter);
                Assert.NotNull(alertCopy);
                var copyChoiceBtn = Assert.IsType<Button>(Assert.Single(alertCopy.Controls.Find("PitStopDupPostCopyMonitor", true)));
                click.Invoke(copyChoiceBtn, new object[] { EventArgs.Empty });
                Assert.Equal(Color.FromArgb(21, 128, 61), copyChoiceBtn.BackColor);
                Assert.Equal(Color.White, copyChoiceBtn.ForeColor);
                var copyRunBtn = Assert.IsType<AntdUI.Button>(Assert.Single(alertCopy.Controls.Find("PitStopRunAutoDuplicate", true)));
                Assert.Equal("补成6页并复制到监控", copyRunBtn.Text);
                click.Invoke(copyRunBtn, new object[] { EventArgs.Empty });

                var deadline2 = DateTime.UtcNow.AddSeconds(6);
                while (!alertCopy.IsDisposed && DateTime.UtcNow < deadline2)
                {
                    Application.DoEvents();
                    await Task.Delay(25);
                }

                string copiedTarget = Path.Combine(monitorDir, Path.GetFileName(pdfCopy));
                Assert.True(File.Exists(pdfCopy));
                Assert.True(File.Exists(copiedTarget));
                Assert.Equal(6, PitStopFinishedSizeService.ReadSavedDocument(pdfCopy, 1).TotalPages);
                Assert.Equal(6, PitStopFinishedSizeService.ReadSavedDocument(copiedTarget, 1).TotalPages);
                Assert.Null(type.GetField("_page", flags).GetValue(presenter));
                Assert.False(view.CanCheckFinishedSize);
            }
            finally
            {
                WindowsFormsApp3.Utils.AppSettings.UpdatePitStopSerialOptions(o => o.SendToMonitorCopy = origCopyPref);
                view.Hide();
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static void WriteNumberedPages(string path, float widthMm, float heightMm, string[] pageTexts)
        {
            float w = widthMm * 72 / 25.4f;
            float h = heightMm * 72 / 25.4f;
            using var pdf = new PdfDocument(new PdfWriter(path));
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            foreach (string text in pageTexts)
            {
                var page = pdf.AddNewPage(new PageSize(w, h));
                page.SetTrimBox(new PdfRectangle(0, 0, w, h));
                new PdfCanvas(page).BeginText().SetFontAndSize(font, 10).MoveText(10, 20).ShowText(text).EndText();
            }
        }

        [UIFact]
        public async Task InitialReadWithMismatchedTrimBoxDoesNotAlertUntilSaved()
        {
            string original = TempPdf();
            string replacement = TempPdf();
            var alerts = new System.Collections.Generic.List<string>();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { },
                showFinishedSizeAlert: (title, _, _, expected, manualPages) =>
                {
                    alerts.Add(title);
                    return (false, expected, manualPages);
                });

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            try
            {
                // 模拟带有未裁切 TrimBox（60x30mm）的原稿 PDF，目标成品尺寸为 28x5mm
                WritePage(original, widthMm: 60f, heightMm: 30f);
                await presenter.OpenPathAsync(original, 1);
                type.GetField("_targetSize", flags).SetValue(presenter, new SizeF(28, 5));
                type.GetField("_manualSizeTarget", flags).SetValue(presenter, false);
                type.GetMethod("UpdateFinishedSizeStatus", flags).Invoke(presenter, null);

                // 刚打开文件尚未修改保存前，必须保持「尺寸待核」且绝不弹窗
                Assert.Equal("尺寸待核", view.LastFinishedSizeLabel);
                Assert.Empty(alerts);

                // 模拟用户在 PitStop 中修改并保存后尺寸仍然不符（31x9mm），更新修改时间模拟真实保存指纹变化
                WritePage(replacement, widthMm: 31f, heightMm: 9f, serialText: "SAVED_AFTER_EDIT");
                File.Replace(replacement, original, null);
                File.SetLastWriteTimeUtc(original, DateTime.UtcNow.AddSeconds(2));
                await presenter.RecheckSavedSizeAsync();
                await presenter.RecheckSavedSizeAsync();
                Assert.Equal("尺寸不符", view.LastFinishedSizeLabel);
                Assert.Single(alerts);
                Assert.Contains("尺寸不符", alerts[0]);
            }
            finally
            {
                if (File.Exists(original)) File.Delete(original);
                if (File.Exists(replacement)) File.Delete(replacement);
            }
        }

        [UIFact]
        public void VerificationAlertFormComputesFullHeightBeforeShow()
        {
            var context = new PitStopVerificationAlertContext
            {
                Title = "PitStop 核对异常 - 尺寸不符",
                Banner = "检测到已保存 PDF 尺寸不符，请核对后再继续！",
                FileName = "测试稿件.pdf",
                ModifiedPdfPath = "C:\\temp\\测试稿件.pdf",
                CheckItems = new[]
                {
                    new PitStopCheckItemResult { Name = "成品尺寸", Badge = "尺寸不符", Detail = "目标 28 × 5 mm\n已保存 TrimBox 31 × 9 mm", Matches = false },
                    new PitStopCheckItemResult { Name = "文档页数", Badge = "页数一致", Detail = "预期 5 页 · 已保存 5 页", Matches = true },
                    new PitStopCheckItemResult { Name = "首尾流水号", Badge = "首尾一致", Detail = "首尾码一致", Matches = true }
                }
            };

            using var form = new PitStopFinishedSizeForm(context);
            // 构造阶段必须已计算出完整内容高度，防止 WinForms Show() 前 child.Visible==false 导致弹窗被压扁成一条
            Assert.True(form.ClientSize.Height >= 320, $"弹窗高度过矮：{form.ClientSize.Height}px");
        }

        private static string TempPdf() => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");

        private static void WritePage(string path, float widthMm = 0, float heightMm = 0,
            int pages = 1, string serialText = null, string firstPageText = null, string lastPageText = null)
        {
            using var pdf = new PdfDocument(new PdfWriter(path));
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            var page = pdf.AddNewPage(new PageSize(200, 100));
            if (widthMm > 0 && heightMm > 0)
                page.SetTrimBox(new PdfRectangle(0, 0, widthMm * 72 / 25.4f, heightMm * 72 / 25.4f));
            else
                page.GetPdfObject().Remove(PdfName.TrimBox);
            string p1Text = firstPageText ?? serialText;
            if (p1Text != null)
            {
                new PdfCanvas(page).BeginText().SetFontAndSize(font, 10).MoveText(20, 50).ShowText(p1Text).EndText();
            }
            for (int index = 1; index < pages; index++)
            {
                var nextPage = pdf.AddNewPage(new PageSize(200, 100));
                if (index == pages - 1 && lastPageText != null)
                {
                    new PdfCanvas(nextPage).BeginText().SetFontAndSize(font, 10).MoveText(20, 50).ShowText(lastPageText).EndText();
                }
            }
        }
    }
}
