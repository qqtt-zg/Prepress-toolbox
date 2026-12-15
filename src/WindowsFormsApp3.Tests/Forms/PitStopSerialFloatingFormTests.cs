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
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;

namespace WindowsFormsApp3.Tests.Forms
{
    [Collection("AppSettingsSerial")]
    public class PitStopSerialFloatingFormTests
    {
        [UIFact]
        public async Task SpecifiedPageAppearsInFloatingHelperAndBadFileClearsPreviousResult()
        {
            string path = Path.Combine(Path.GetTempPath(), "铭牌 " + Guid.NewGuid().ToString("N") + ".pdf");
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { });
            try
            {
                using (var doc = new PdfDocument(new PdfWriter(path)))
                {
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    new PdfCanvas(doc.AddNewPage()).BeginText().SetFontAndSize(font, 12)
                        .MoveText(60, 600).ShowText("SERIAL: DD0001-DD0002").EndText();
                    new PdfCanvas(doc.AddNewPage()).BeginText().SetFontAndSize(font, 12)
                        .MoveText(60, 600).ShowText("SERIAL: AA0051-AA0053").EndText();
                }

                await presenter.OpenPathAsync(path, 2);
                var source = Assert.Single(view.Controls.Find("PitStopSource", true));
                var pageTag = Assert.Single(view.Controls.Find("PitStopPageTag", true));
                var rangeCard = Assert.Single(view.Controls.Find("PitStopSerialRange", true));
                var preview = Assert.Single(view.Controls.Find("PitStopPreview", true));
                Assert.Equal("P2/2", pageTag.Text);
                Assert.Contains("铭牌", source.Text);
                Assert.Contains("AA0051", rangeCard.Text);
                Assert.Contains("AA0053", rangeCard.Text);
                Assert.Contains("Helvetica", rangeCard.Text);
                Assert.Contains("12 pt", rangeCard.Text);
                Assert.Contains("AA%Page Number;padding=4;offset=50%", preview.Text);
                Assert.DoesNotContain("DD", preview.Text);

                await presenter.OpenPathAsync(path + ".missing", 1);
                Assert.Empty(preview.Text);
                Assert.NotEqual("P2/2", pageTag.Text);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [UIFact]
        public async Task PrefixSwitchRemembersLastSelectionAcrossDroppedAndOpenedFiles()
        {
            string plainPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + " 100张.pdf");
            string snPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + " 30张.pdf");
            string snDotPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + " 45张.pdf");
            string serialNoPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + " 40张.pdf");
            var savedOptions = AppSettings.PitStopSerialOptions;
            AppSettings.PitStopSerialOptions = new PitStopSerialOptions();

            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, options => AppSettings.PitStopSerialOptions = options, openDroppedFile: _ => { });
            var preview = Assert.Single(view.Controls.Find("PitStopPreview", true));
            var range = Assert.Single(view.Controls.Find("PitStopSerialRange", true));
            var confirmJob = Assert.Single(view.Controls.Find("PitStopConfirmJob", true));
            var prefixSwitch = Assert.Single(view.Controls.Find("PitStopToggleSerialPrefix", true));
            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                view.Show();
                void WritePdf(string path, string text, int pages = 1)
                {
                    using var pdf = new PdfDocument(new PdfWriter(path));
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    for (int page = 0; page < pages; page++)
                    {
                        new PdfCanvas(pdf.AddNewPage()).BeginText().SetFontAndSize(font, 12).MoveText(60, 600)
                            .ShowText(text).EndText();
                    }
                }

                WritePdf(plainPath, "122S0011226-122S1001226");
                WritePdf(snPath, "S/N:GNC10082BXII5328V1-S/N:GNC10082BXII5357V1", pages: 2);
                WritePdf(snDotPath, "S/N.:GCP10402BXII3683V1-GCP10402BXII3727V1");
                WritePdf(serialNoPath, "Serial No.: DA3960001-DA3960040");

                // 1. 原稿无前缀时：卡片内前缀开关完全隐藏，不会误加前缀
                await presenter.OpenPathAsync(plainPath, 1);
                Assert.False(prefixSwitch.Visible);
                Assert.DoesNotContain("S/N:", preview.Text);

                // 2. 原稿带 S/N:：按需显示开关；点击开启后记住用户选择，下次打开/拖入新稿自动恢复。
                await presenter.OpenPathAsync(snPath, 1);
                const string snTemplate = "GNC10082BXII%Page Number;padding=4;offset=5327%V1";
                Assert.True(prefixSwitch.Visible);
                Assert.Equal("S/N: 不附带", prefixSwitch.Text);
                Assert.Contains(snTemplate, preview.Text);
                Assert.DoesNotContain("S/N:", range.Text);

                onClick.Invoke(prefixSwitch, new object[] { EventArgs.Empty });
                Assert.Equal("S/N: 已附带", prefixSwitch.Text);
                Assert.True(AppSettings.PitStopSerialOptions.IncludeDetectedPrefix);
                Assert.Contains("S/N:GNC10082BXII5328V1", range.Text);
                Assert.Contains("S/N:" + snTemplate, preview.Text);

                // 同文件翻页保持开启
                await presenter.OpenPathAsync(snPath, 2);
                Assert.True(prefixSwitch.Visible);
                Assert.Equal("S/N: 已附带", prefixSwitch.Text);
                Assert.Contains("S/N:" + snTemplate, preview.Text);
                File.SetLastWriteTimeUtc(snPath, File.GetLastWriteTimeUtc(snPath).AddMinutes(1));
                await presenter.OpenPathAsync(snPath, 1);
                Assert.Contains("S/N:" + snTemplate, preview.Text);

                // 3. 切到无前缀原稿后隐藏开关（不会误加前缀），但仍保留上次的开启偏好。
                await presenter.OpenPathAsync(plainPath, 1);
                Assert.False(prefixSwitch.Visible);
                Assert.DoesNotContain("S/N:", preview.Text);
                Assert.True(AppSettings.PitStopSerialOptions.IncludeDetectedPrefix);

                // 4. 拖入带 S/N.: 的新稿时自动恢复上一次开启的选择，并保留新稿原样前缀字样。
                await presenter.OpenDroppedAsync(snDotPath);
                const string snDotTemplate = "GCP10402BXII%Page Number;padding=4;offset=3682%V1";
                Assert.True(prefixSwitch.Visible);
                Assert.Equal("S/N.: 已附带", prefixSwitch.Text);
                Assert.Contains("S/N.:GCP10402BXII3683V1", range.Text);
                Assert.Contains("S/N.:" + snDotTemplate, preview.Text);

                // 5. 关闭开关后同步记住关闭状态，再拖入新稿自动恢复为「不附带」。
                onClick.Invoke(prefixSwitch, new object[] { EventArgs.Empty });
                Assert.Equal("S/N.: 不附带", prefixSwitch.Text);
                Assert.False(AppSettings.PitStopSerialOptions.IncludeDetectedPrefix);
                Assert.DoesNotContain("S/N.:", preview.Text);

                await presenter.OpenDroppedAsync(serialNoPath);
                Assert.True(prefixSwitch.Visible);
                Assert.Equal("Serial No.: 不附带", prefixSwitch.Text);
                Assert.DoesNotContain("Serial No.:", preview.Text);

                using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
                {
                    timer.Tick += (_, _) =>
                    {
                        var form = Application.OpenForms.OfType<PitStopJobConfirmationForm>().FirstOrDefault();
                        if (form == null)
                            return;
                        timer.Stop();
                        var preset = form.Controls.Find("PitStopUseSerialPrefix", true).FirstOrDefault();
                        if (preset != null)
                            onClick.Invoke(preset, new object[] { EventArgs.Empty });
                        form.DialogResult = DialogResult.OK;
                    };
                    timer.Start();
                    onClick.Invoke(confirmJob, new object[] { EventArgs.Empty });
                }

                Assert.Equal("Serial No.: 已附带", prefixSwitch.Text);
                Assert.Contains("Serial No.: DA3960001", range.Text);
                Assert.Contains("Serial No.: DA396%Page Number;padding=4;offset=0%", preview.Text);
                Assert.True(AppSettings.PitStopSerialOptions.IncludeDetectedPrefix);
            }
            finally
            {
                AppSettings.PitStopSerialOptions = savedOptions;
                foreach (string file in new[] { plainPath, snPath, snDotPath, serialNoPath })
                {
                    if (File.Exists(file))
                        File.Delete(file);
                }
            }
        }

        [StaFact]
        public void UnrelatedSettingsKeepTheConfirmationAndChangingCountingRulesRefreshesScreenOcr()
        {
            var savedOptions = AppSettings.PitStopSerialOptions;
            AppSettings.PitStopSerialOptions = new PitStopSerialOptions();
            try
            {
                using var view = new PitStopSerialFloatingForm();
                using var presenter = new PitStopSerialPresenter(view, options => AppSettings.PitStopSerialOptions = options);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(PitStopSerialPresenter);
                var confirmed = type.GetField("_confirmedCounter", flags);
                var mapping = type.GetField("_mappingConfirmed", flags);
                var serial = type.GetField("_serial", flags);
                type.GetField("_ocrSerial", flags).SetValue(presenter, "SERIAL: AA0051-AA0053");
                type.GetMethod("RefreshScreenAnalysis", flags).Invoke(presenter, null);
                var selected = ((PitStopSerialExtractResult)serial.GetValue(presenter)).Selected;
                Assert.NotNull(selected);
                confirmed.SetValue(presenter, selected);
                mapping.SetValue(presenter, true);

                presenter.ApplyOptions(new PitStopSerialOptions { BackupDirectory = @"D:\当天稿件", IncludeDetectedPrefix = true });
                Assert.Same(selected, confirmed.GetValue(presenter));
                Assert.True((bool)mapping.GetValue(presenter));

                presenter.ApplyOptions(new PitStopSerialOptions
                {
                    BackupDirectory = @"D:\当天稿件",
                    IncludeDetectedPrefix = true,
                    TailWidth = 5
                });
                Assert.Null(confirmed.GetValue(presenter));
                Assert.False((bool)mapping.GetValue(presenter));
                Assert.Null(((PitStopSerialExtractResult)serial.GetValue(presenter)).Selected);
            }
            finally
            {
                AppSettings.PitStopSerialOptions = savedOptions;
            }
        }

        [StaFact]
        public void ReadCaptureAndPasteButtonsDispatchTheirOwnCommands()
        {
            using var view = new PitStopSerialFloatingForm();
            var read = Assert.Single(view.Controls.Find("PitStopReadAcrobat", true));
            var capture = Assert.Single(view.Controls.Find("PitStopCaptureOcr", true));
            var paste = Assert.Single(view.Controls.Find("PitStopPasteFirst", true));
            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            PitStopHelperCommand? dispatched = null;
            view.Command += command => dispatched = command;

            onClick.Invoke(read, new object[] { EventArgs.Empty });
            Assert.Equal(PitStopHelperCommand.ReadAcrobat, dispatched);
            onClick.Invoke(capture, new object[] { EventArgs.Empty });
            Assert.Equal(PitStopHelperCommand.CaptureOcr, dispatched);
            Assert.False(paste.Enabled);
            view.Display(new PitStopFloatingDisplayModel { HasDocument = true, CanCopyFirst = true, CanCopyTemplate = false });
            Assert.False(paste.Enabled);
            view.Display(new PitStopFloatingDisplayModel { HasDocument = true, CanCopyFirst = true, CanCopyTemplate = true });
            Assert.True(paste.Enabled);
            Assert.Equal("填变量", paste.Text);
            Assert.Same(read.Parent, paste.Parent);
            Assert.True(read.Right < paste.Left);
            onClick.Invoke(paste, new object[] { EventArgs.Empty });
            Assert.Equal(PitStopHelperCommand.PasteFirst, dispatched);
        }

        [UIFact]
        public async Task LinkedPdfClearsExtractedDataWhenClosedOrSwitchedOrSavedAs()
        {
            string path = Path.Combine(Path.GetTempPath(), "防呆测试 " + Guid.NewGuid().ToString("N") + ".pdf");
            var linkedState = AcrobatLinkedDocState.Active;
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { }, checkLinkedDocumentState: (_, _) => linkedState);
            var pageTag = Assert.Single(view.Controls.Find("PitStopPageTag", true));
            var status = Assert.Single(view.Controls.Find("PitStopStatus", true));
            var paste = Assert.Single(view.Controls.Find("PitStopPasteFirst", true));
            var copyTemplate = Assert.Single(view.Controls.Find("PitStopCopyTemplate", true));
            var preview = Assert.Single(view.Controls.Find("PitStopPreview", true));
            try
            {
                using (var doc = new PdfDocument(new PdfWriter(path)))
                {
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    new PdfCanvas(doc.AddNewPage()).BeginText().SetFontAndSize(font, 12)
                        .MoveText(60, 600).ShowText("S/N:AA0051-AA0053").EndText();
                }

                var linked = new AcrobatActiveDocState
                {
                    SchemaVersion = 1,
                    Seq = 1,
                    AcrobatPid = 1234,
                    SessionId = Guid.NewGuid(),
                    WindowHandle = "0x1000",
                    HasActiveDoc = true,
                    NeedsSave = false,
                    PageNumber = 1,
                    TotalPages = 1,
                    FilePath = path
                };

                // 1. 正常处于当前 PDF 时保留数据
                await presenter.OpenPathAsync(path, 1, linked);
                Assert.Equal("P1/1", pageTag.Text);
                Assert.True(paste.Enabled);
                Assert.True(copyTemplate.Enabled);
                Assert.Contains("AA%Page Number;padding=4;offset=50%", preview.Text);
                Assert.True(presenter.CheckLinkedDocumentStillOpen());

                // 1.5 原稿仍在 Acrobat 后台标签页打开，仅切去看了别的 PDF -> 不清空数据，仅锁住填变量并醒目提示防串稿
                linkedState = AcrobatLinkedDocState.BackgroundTab;
                Assert.True(presenter.CheckLinkedDocumentStillOpen());
                Assert.Equal("P1/1", pageTag.Text);
                Assert.False(paste.Enabled);
                Assert.Contains("AA%Page Number;padding=4;offset=50%", preview.Text);
                Assert.Contains("当前已切到其他 PDF", status.Text);

                // 切回原稿后立即自动解锁恢复
                linkedState = AcrobatLinkedDocState.Active;
                Assert.True(presenter.CheckLinkedDocumentStillOpen());
                Assert.True(paste.Enabled);
                Assert.DoesNotContain("当前已切到其他 PDF", status.Text);

                // 2. 原稿已不在打开列表（关闭并切到另一份，或原生另存为新路径）-> 立刻清空旧数据
                linkedState = AcrobatLinkedDocState.SwitchedOrSavedAs;
                Assert.False(presenter.CheckLinkedDocumentStillOpen());
                Assert.Equal("待读取", pageTag.Text);
                Assert.False(paste.Enabled);
                Assert.False(copyTemplate.Enabled);
                Assert.Empty(preview.Text);
                Assert.Contains("已切换或另存", status.Text);

                // 3. 重新读入后原 PDF 被关闭 -> 同样立刻清空旧数据
                linkedState = AcrobatLinkedDocState.Active;
                await presenter.OpenPathAsync(path, 1, linked);
                Assert.Equal("P1/1", pageTag.Text);
                linkedState = AcrobatLinkedDocState.Closed;
                Assert.False(presenter.CheckLinkedDocumentStillOpen());
                Assert.Equal("待读取", pageTag.Text);
                Assert.False(paste.Enabled);
                Assert.False(copyTemplate.Enabled);
                Assert.Contains("已关闭", status.Text);
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [StaFact]
        public void CompactPanelKeepsPrimaryActionsTogetherAndTogglesDetails()
        {
            using var view = new PitStopSerialFloatingForm();
            var compact = view.ClientSize;
            var read = Assert.Single(view.Controls.Find("PitStopReadAcrobat", true));
            var capture = Assert.Single(view.Controls.Find("PitStopCaptureOcr", true));
            var copy = Assert.Single(view.Controls.Find("PitStopCopyTemplate", true));
            var details = Assert.Single(view.Controls.Find("PitStopDetails", true));
            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);

            // 主操作行去掉「选PDF」后保持小巧尺寸（316px 宽、24px 高按钮）
            Assert.Empty(view.Controls.Find("PitStopOpen", true));
            Assert.InRange(compact.Width * 96 / view.DeviceDpi, 290, 330);
            Assert.InRange(compact.Height * 96 / view.DeviceDpi, 72, 120);
            Assert.InRange(read.Height * 96 / view.DeviceDpi, 22, 26);
            Assert.Same(read.Parent, capture.Parent);
            Assert.Same(read.Parent, copy.Parent);

            onClick.Invoke(details, new object[] { EventArgs.Empty });
            Assert.Equal("收起", details.Text);
            Assert.Equal(compact.Width, view.ClientSize.Width);
            Assert.True(view.ClientSize.Height > compact.Height);

            // 验证顶部「详情」、主按钮与详情展开后的所有按钮文字均完整显示不截断
            foreach (string name in new[]
            {
                "PitStopDetails",
                "PitStopReadAcrobat", "PitStopPasteFirst", "PitStopCopyTemplate", "PitStopCaptureOcr",
                "PitStopPreviousPage", "PitStopNextPage", "PitStopRegions", "PitStopConfirmJob",
                "PitStopCopyFirst", "PitStopCopyPo", "PitStopSettings"
            })
            {
                var btn = Assert.IsAssignableFrom<Button>(Assert.Single(view.Controls.Find(name, true)));
                int textW = TextRenderer.MeasureText(btn.Text, btn.Font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                Assert.True(btn.Width >= textW + 8,
                    $"Button '{btn.Text}' ({name}) width {btn.Width}px is too narrow for text width {textW}px");
            }

            onClick.Invoke(details, new object[] { EventArgs.Empty });
            Assert.Equal("详情", details.Text);
            Assert.Equal(compact, view.ClientSize);
        }

        [UIFact]
        public async Task LongSerialRangeAndProductStyleRenderCompletelyWithoutTruncation()
        {
            string path = Path.Combine(Path.GetTempPath(), "超长号-" + Guid.NewGuid().ToString("N") + ".pdf");
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { });
            try
            {
                using (var doc = new PdfDocument(new PdfWriter(path)))
                {
                    var bold = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
                    var regular = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    var canvas = new PdfCanvas(doc.AddNewPage());
                    canvas.BeginText().SetFontAndSize(bold, 6.5f).SetCharacterSpacing(0.45f)
                        .MoveText(60, 680).ShowText("DA396UK02050127000001").EndText();
                    canvas.BeginText().SetFontAndSize(regular, 10f)
                        .MoveText(60, 120).ShowText("SERIAL: DA396UK02050127000001-DA396UK02050127000200").EndText();
                }

                await presenter.OpenPathAsync(path, 1);
                var rangeCard = Assert.Single(view.Controls.Find("PitStopSerialRange", true));
                Assert.True(rangeCard.Height > 40);
                Assert.Contains("DA396UK02050127000001", rangeCard.Text);
                Assert.Contains("DA396UK02050127000200", rangeCard.Text);
                Assert.Contains("Helvetica-Bold", rangeCard.Text);
                Assert.Contains("6.5 pt", rangeCard.Text);
                Assert.Contains("字距 +0.45 pt", rangeCard.Text);
                Assert.Contains("来源待核对", rangeCard.Text);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [StaFact]
        public void PoStatusDoesNotChangeWhetherSerialButtonsAreReady()
        {
            using var view = new PitStopSerialFloatingForm();
            var copyTemplate = Assert.Single(view.Controls.Find("PitStopCopyTemplate", true));
            var copyFirst = Assert.Single(view.Controls.Find("PitStopCopyFirst", true));
            var copyPo = Assert.Single(view.Controls.Find("PitStopCopyPo", true));
            var model = new PitStopFloatingDisplayModel
            {
                HasDocument = true,
                CanCopyTemplate = true,
                CanCopyFirst = true,
                PoStatus = PitStopPoStatus.Consistent
            };
            view.Display(model);
            Color readyColor = copyTemplate.BackColor;

            foreach (PitStopPoStatus status in Enum.GetValues(typeof(PitStopPoStatus)))
            {
                model.PoStatus = status;
                view.Display(model);
                Assert.True(copyTemplate.Enabled);
                Assert.True(copyFirst.Enabled);
                Assert.Equal(readyColor, copyTemplate.BackColor);
                Assert.False(copyPo.Enabled);
            }

            model.CanCopyTemplate = false;
            model.PoStatus = PitStopPoStatus.Consistent;
            view.Display(model);
            Assert.False(copyTemplate.Enabled);
        }

        [StaFact]
        public void LongRangeWrapsAndGrownPanelRemainsInsideWorkArea()
        {
            using var view = new PitStopSerialFloatingForm();
            var area = Screen.FromControl(view).WorkingArea;
            view.Location = new Point(area.Left, area.Bottom - view.Height);
            var card = Assert.Single(view.Controls.Find("PitStopSerialRange", true));

            void ShowRange(string prefix)
            {
                var serial = PitStopSerialParserService.ParseSerial($"{prefix}0051到{prefix}0053");
                view.Display(new PitStopFloatingDisplayModel
                {
                    HasDocument = true,
                    Counter = serial.Selected,
                    FirstCode = serial.FirstCode,
                    LastCode = serial.LastCode
                });
            }

            ShowRange(new string('A', 18));
            int twoLineHeight = card.Height;
            Assert.True(view.Bottom <= area.Bottom);

            ShowRange(new string('A', 60));
            Assert.True(card.Height > twoLineHeight);
            Assert.True(view.Bottom <= area.Bottom);
        }

        [StaFact]
        public void PoBadgeExpandsToFitLongerStatusTextWithoutClipping()
        {
            using var view = new PitStopSerialFloatingForm();
            var badge = Assert.Single(view.Controls.Find("PitStopPoBadge", true));

            foreach (PitStopPoStatus status in Enum.GetValues(typeof(PitStopPoStatus)))
            {
                view.Display(new PitStopFloatingDisplayModel
                {
                    HasDocument = true,
                    PoStatus = status,
                    StatusMessage = "测试状态"
                });
                int textWidth = TextRenderer.MeasureText(badge.Text, badge.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                Assert.True(badge.Width >= textWidth + 6,
                    $"Badge '{badge.Text}' width {badge.Width}px is narrower than measured text {textWidth}px");
            }
        }

        [StaFact]
        public void FloatingHostRunsOnIndependentThreadAndStaysEnabledDuringMainThreadModal()
        {
            using var host = new PitStopFloatingHost(_ => { });
            host.Show();

            Assert.True(host.IsVisible);
            Assert.NotEqual(System.Threading.Thread.CurrentThread.ManagedThreadId, host.UiThreadId);
            Assert.True(host.QueryOnUiThread(form => form.IsNativeTopMost()));

            bool enabledDuringModal = false;
            bool topMostDuringModal = false;
            using (var modal = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Size = new Size(120, 80) })
            {
                modal.Shown += (_, _) =>
                {
                    enabledDuringModal = host.QueryOnUiThread(form => PitStopFloatingNative.IsWindowEnabled(form.Handle));
                    topMostDuringModal = host.QueryOnUiThread(form => form.IsNativeTopMost());
                    modal.Close();
                };
                modal.ShowDialog();
            }

            Assert.True(enabledDuringModal);
            Assert.True(topMostDuringModal);

            host.Hide();
            host.Show();
            Assert.True(host.QueryOnUiThread(form => form.IsNativeTopMost()));
        }

        [StaFact]
        public void RegionPickerPreservesNormalizedRegionsAcrossResizeAndMove()
        {
            using var bmp = new Bitmap(400, 600);
            var body = new RectangleF(0.1f, 0.1f, 0.8f, 0.35f);
            var instructions = new RectangleF(0.1f, 0.55f, 0.8f, 0.35f);
            using var form = new PitStopRegionPickerForm(bmp, body, instructions);
            var _ = form.Handle;
            form.Size = new Size(900, 760);
            form.Location = new Point(40, 40);

            Assert.Equal(body, form.Body);
            Assert.Equal(instructions, form.Instructions);
        }

        [StaFact]
        public void FloatingHostDisposeImmediatelyAfterShowDoesNotThrow()
        {
            var host = new PitStopFloatingHost(_ => { });
            host.Show();
            host.Dispose();
            Assert.False(host.IsVisible);
            Assert.False(host.QueryOnUiThread(form => form.Visible));
        }

        [UIFact]
        public async Task PoBadgeIsHiddenWhenPdfHasNoPoAndAppearsWhenPoIsDetected()
        {
            string noPoPath = Path.Combine(Path.GetTempPath(), "NoPo-" + Guid.NewGuid().ToString("N") + ".pdf");
            string withPoPath = Path.Combine(Path.GetTempPath(), "WithPo-" + Guid.NewGuid().ToString("N") + ".pdf");
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { });
            var badge = Assert.Single(view.Controls.Find("PitStopPoBadge", true));
            try
            {
                view.Show();
                using (var doc = new PdfDocument(new PdfWriter(noPoPath)))
                {
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    new PdfCanvas(doc.AddNewPage()).BeginText().SetFontAndSize(font, 12)
                        .MoveText(60, 600).ShowText("POWER: 3000W  SERIAL: AA0001-AA0010").EndText();
                }
                await presenter.OpenPathAsync(noPoPath, 1);
                Assert.False(badge.Visible);

                using (var doc = new PdfDocument(new PdfWriter(withPoPath)))
                {
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    var canvas = new PdfCanvas(doc.AddNewPage());
                    canvas.BeginText().SetFontAndSize(font, 12).MoveText(60, 650).ShowText("PO NO.: 5199272-UK").EndText();
                    canvas.BeginText().SetFontAndSize(font, 12).MoveText(60, 200).ShowText("SERIAL: AA0001-AA0010").EndText();
                }
                await presenter.OpenPathAsync(withPoPath, 1);
                Assert.True(badge.Visible);
                Assert.Equal("PO 待核对", badge.Text);
            }
            finally
            {
                if (File.Exists(noPoPath)) File.Delete(noPoPath);
                if (File.Exists(withPoPath)) File.Delete(withPoPath);
            }
        }

        [UIFact]
        public async Task DroppingPdfReadsAndOpensFileWhileInvalidPdfDoesNotOpen()
        {
            string goodPdf = Path.Combine(Path.GetTempPath(), "DropGood-" + Guid.NewGuid().ToString("N") + ".pdf");
            string badPdf = Path.Combine(Path.GetTempPath(), "DropBad-" + Guid.NewGuid().ToString("N") + ".pdf");
            string openedPath = null;
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { }, openDroppedFile: path => openedPath = path);
            try
            {
                using (var doc = new PdfDocument(new PdfWriter(goodPdf)))
                {
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    new PdfCanvas(doc.AddNewPage()).BeginText().SetFontAndSize(font, 12)
                        .MoveText(60, 600).ShowText("SERIAL: AA0051-AA0053").EndText();
                }

                await presenter.OpenDroppedAsync(goodPdf);
                Assert.NotNull(openedPath);
                Assert.True(File.Exists(openedPath));
                Assert.Equal(Path.GetFileName(goodPdf), Path.GetFileName(openedPath));

                openedPath = null;
                File.WriteAllText(badPdf, "not a pdf");
                await presenter.OpenDroppedAsync(badPdf);
                Assert.Null(openedPath);
            }
            finally
            {
                if (File.Exists(goodPdf)) File.Delete(goodPdf);
                if (File.Exists(badPdf)) File.Delete(badPdf);
            }
        }

        [UIFact]
        public async Task QuickReleaseButtonInCardReleasesByFirstCodeAndUserCount()
        {
            string mismatchPdf = Path.Combine(Path.GetTempPath(), "631 HYS001747 300张 " + Guid.NewGuid().ToString("N") + ".pdf");
            string matchingPdf = Path.Combine(Path.GetTempPath(), "631 HYS001747 220张 " + Guid.NewGuid().ToString("N") + ".pdf");
            var savedOptions = AppSettings.PitStopSerialOptions;
            AppSettings.PitStopSerialOptions = new PitStopSerialOptions { IncludeDetectedPrefix = true };

            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, options => AppSettings.PitStopSerialOptions = options);
            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                view.Show();
                void WriteRangePdf(string path)
                {
                    using var doc = new PdfDocument(new PdfWriter(path));
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    new PdfCanvas(doc.AddNewPage()).BeginText().SetFontAndSize(font, 12)
                        .MoveText(60, 600).ShowText("S/N: GCMS10012BXII4863V1-GCMS10012BXII5082V1").EndText();
                }

                WriteRangePdf(mismatchPdf);
                WriteRangePdf(matchingPdf);

                // 1. 数量不符（220号 ≠ 300张）：填变量与复制字段禁用，卡片右上角（方案B）出现「确认放行」按钮且文字不切边
                await presenter.OpenPathAsync(mismatchPdf, 1);
                var pasteBtn = Assert.IsAssignableFrom<Button>(Assert.Single(view.Controls.Find("PitStopPasteFirst", true)));
                var copyBtn = Assert.IsAssignableFrom<Button>(Assert.Single(view.Controls.Find("PitStopCopyTemplate", true)));
                var releaseBtn = Assert.IsAssignableFrom<Button>(Assert.Single(view.Controls.Find("PitStopQuickRelease", true)));
                var rangeCard = Assert.Single(view.Controls.Find("PitStopSerialRange", true));
                var preview = Assert.Single(view.Controls.Find("PitStopPreview", true));
                var status = Assert.Single(view.Controls.Find("PitStopStatus", true));

                Assert.False(pasteBtn.Enabled);
                Assert.False(copyBtn.Enabled);
                Assert.True(releaseBtn.Visible);
                Assert.Equal("确认放行", releaseBtn.Text);
                int neededW = TextRenderer.MeasureText(releaseBtn.Text, releaseBtn.Font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                Assert.True(releaseBtn.Width >= neededW + 6, $"确认放行按钮宽度不足：{releaseBtn.Width} < {neededW + 6}");

                // 2. 点击「确认放行」按首码放行 300 个：止码更新为 5162V1，按钮立刻解锁，放行按钮自动隐藏
                PitStopQuickReleaseRequest capturedRequest = null;
                presenter.QuickReleasePrompt = req =>
                {
                    capturedRequest = req;
                    return req.Bases[0].WithCount(300);
                };
                onClick.Invoke(releaseBtn, new object[] { EventArgs.Empty });

                Assert.NotNull(capturedRequest);
                Assert.Equal(300, capturedRequest.OrderQuantity);
                Assert.Equal("S/N: ", capturedRequest.ActiveOutputPrefix);
                Assert.True(pasteBtn.Enabled);
                Assert.True(copyBtn.Enabled);
                Assert.False(releaseBtn.Visible);
                Assert.Contains("S/N: GCMS10012BXII4863V1", rangeCard.Text);
                Assert.Contains("S/N: GCMS10012BXII5162V1", rangeCard.Text);
                Assert.Contains("S/N: GCMS10012BXII%Page Number;padding=4;offset=4862%V1", preview.Text);
                Assert.Contains("300 号", status.Text);

                // 3. 核对智能预检参数与后台静默验收基线同步更新为 300 页 + 止码 5162V1
                var buildSmart = typeof(PitStopSerialPresenter).GetMethod("BuildSmartPreflightValues",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                var smartValues = (PitStopSmartPreflightValues)buildSmart.Invoke(presenter, null);
                Assert.NotNull(smartValues);
                Assert.Equal("S/N: GCMS10012BXII4863V1", smartValues.FirstCode);
                Assert.Equal("S/N: GCMS10012BXII5162V1", smartValues.LastCode);
                Assert.Equal(300, smartValues.PageCount);

                // 4. 正常匹配稿件（220张）：确认放行按钮保持隐藏
                await presenter.OpenPathAsync(matchingPdf, 1);
                Assert.True(pasteBtn.Enabled);
                Assert.True(copyBtn.Enabled);
                Assert.False(releaseBtn.Visible);
            }
            finally
            {
                AppSettings.PitStopSerialOptions = savedOptions;
                if (File.Exists(mismatchPdf)) File.Delete(mismatchPdf);
                if (File.Exists(matchingPdf)) File.Delete(matchingPdf);
            }
        }

        [UIFact]
        public void QuickReleaseFormPreFillsOrderQuantityAndValidatesUserInput()
        {
            var mismatch = PitStopSerialParserService.ParseSerial(
                "S/N: GCMS10012BXII4863V1-GCMS10012BXII5082V1", 4, smartDiff: true, orderQuantity: 300);
            var bases = PitStopSerialParserService.BuildReleaseBases(mismatch, 4);
            var request = new PitStopQuickReleaseRequest
            {
                Bases = bases,
                ActiveOutputPrefix = "S/N: ",
                CopiesPerNumber = 1,
                OrderQuantity = 300,
                Variable = "%Page Number%",
                StartPage = 1,
                Reason = mismatch.Warning
            };

            using var form = new PitStopQuickReleaseForm(request);
            form.Show();
            var countInput = Assert.IsType<AntdUI.Input>(Assert.Single(form.Controls.Find("PitStopReleaseCountInput", true)));
            var lastCodeLabel = Assert.IsType<Label>(Assert.Single(form.Controls.Find("PitStopReleaseLastCode", true)));
            var pagesLabel = Assert.IsType<Label>(Assert.Single(form.Controls.Find("PitStopReleasePagesPreview", true)));
            var carryHint = Assert.IsType<Label>(Assert.Single(form.Controls.Find("PitStopReleaseCarryHint", true)));
            var confirmBtn = Assert.IsType<AntdUI.Button>(Assert.Single(form.Controls.Find("PitStopReleaseConfirm", true)));

            // 默认自动填入文件名张数 300
            Assert.Equal("300", countInput.Text);
            Assert.Contains("S/N: GCMS10012BXII5162V1", lastCodeLabel.Text);
            Assert.Contains("300 页", pagesLabel.Text);
            Assert.False(carryHint.Visible);
            Assert.True(confirmBtn.Enabled);

            // 非法输入禁用确认
            countInput.Text = "0";
            Assert.False(confirmBtn.Enabled);

            // 输入超位数量触发进位提醒，确认后返回按首码推算的新计数段
            countInput.Text = "5200";
            Assert.True(confirmBtn.Enabled);
            Assert.True(carryHint.Visible);
            Assert.Contains("5 位", carryHint.Text);
            confirmBtn.PerformClick();
            Assert.NotNull(form.ReleasedCounter);
            Assert.Equal(5200, form.ReleasedCounter.Count);
            Assert.Equal("GCMS10012BXII10062V1", form.ReleasedCounter.LastCode);
        }

        [UIFact]
        public void QuickReleaseFormSwitchesBetweenInstructionAndBodyFirstCodeOptions()
        {
            var serial = PitStopSerialParserService.ParseSerial("编辑内容：V20261000001-V20261000045", 4);
            var instructionCounter = serial.Selected;
            var bodyCounter = PitStopSerialParserService.BuildCounterFromBodyCode("V2026100001", instructionCounter, 4);

            var request = new PitStopQuickReleaseRequest
            {
                Bases = new[] { instructionCounter, bodyCounter },
                BaseLabels = new[]
                {
                    "说明区 · 12位 · V2026100[0001]",
                    "正文实印 · 11位 · V202610[0001]"
                },
                ActiveOutputPrefix = "",
                CopiesPerNumber = 1,
                OrderQuantity = null,
                Variable = "%Page Number%",
                StartPage = 1,
                Reason = "流水号歧义：正文实印 V2026100001（11位）≠ 说明首码 V20261000001（12位），请核对并确认放行"
            };

            using var form = new PitStopQuickReleaseForm(request);
            form.Show();
            var firstCodeLabel = Assert.IsType<Label>(Assert.Single(form.Controls.Find("PitStopReleaseFirstCode", true)));
            var segmentSelect = Assert.IsType<AntdUI.Select>(Assert.Single(form.Controls.Find("PitStopReleaseSegment", true)));
            var countInput = Assert.IsType<AntdUI.Input>(Assert.Single(form.Controls.Find("PitStopReleaseCountInput", true)));
            var lastCodeLabel = Assert.IsType<Label>(Assert.Single(form.Controls.Find("PitStopReleaseLastCode", true)));
            var templateLabel = Assert.IsType<Label>(Assert.Single(form.Controls.Find("PitStopReleaseTemplate", true)));
            var confirmBtn = Assert.IsType<AntdUI.Button>(Assert.Single(form.Controls.Find("PitStopReleaseConfirm", true)));

            Assert.Equal("45", countInput.Text);
            Assert.Equal("V20261000001", firstCodeLabel.Text);
            Assert.Contains("V20261000045", lastCodeLabel.Text);
            Assert.Contains("V2026100%Page Number;padding=4;offset=0%", templateLabel.Text);

            // 切换到「正文实印」项，首码/止码/变量字段实时同步为 11 位
            segmentSelect.SelectedIndex = 1;
            Assert.Equal("V2026100001", firstCodeLabel.Text);
            Assert.Contains("V2026100045", lastCodeLabel.Text);
            Assert.Contains("V202610%Page Number;padding=4;offset=0%", templateLabel.Text);

            confirmBtn.PerformClick();
            Assert.NotNull(form.ReleasedCounter);
            Assert.Equal("V2026100001", form.ReleasedCounter.FirstCode);
            Assert.Equal("V2026100045", form.ReleasedCounter.LastCode);
            Assert.Equal(45, form.ReleasedCounter.Count);
        }

        [UIFact]
        public async Task FloatingFormDisplaysThreeFieldCrossCheckMatchAndLotMismatch()
        {
            string matchPdf = Path.Combine(Path.GetTempPath(), "pitstop-3check-ok-" + Guid.NewGuid().ToString("N") + ".pdf");
            string mismatchPdf = Path.Combine(Path.GetTempPath(), "pitstop-3check-bad-" + Guid.NewGuid().ToString("N") + ".pdf");
            var savedOptions = AppSettings.PitStopSerialOptions;
            AppSettings.PitStopSerialOptions = new PitStopSerialOptions();

            void WriteMetroPdf(string path, string bodyLot)
            {
                using var doc = new PdfDocument(new PdfWriter(path));
                var page = doc.AddNewPage(new iText.Kernel.Geom.PageSize(708, 564));
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var c = new PdfCanvas(page);
                c.BeginText().SetFontAndSize(font, 10).SetTextMatrix(128, 430).ShowText("XPO Logistics").EndText();
                c.BeginText().SetFontAndSize(font, 8).SetTextMatrix(128, 294).ShowText("Cust. Order No.").EndText();
                c.BeginText().SetFontAndSize(font, 8).SetTextMatrix(192, 294).ShowText("Production Date").EndText();
                c.BeginText().SetFontAndSize(font, 12).SetTextMatrix(128, 274).ShowText("73843958").EndText();
                c.BeginText().SetFontAndSize(font, 12).SetTextMatrix(192, 274).ShowText("26.12.2026").EndText();
                c.BeginText().SetFontAndSize(font, 8).SetTextMatrix(296, 194).ShowText("Lot No.").EndText();
                c.BeginText().SetFontAndSize(font, 12).SetTextMatrix(296, 178).ShowText(bodyLot).EndText();

                string fontPath = new[]
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Fonts", "NotoSansSC-Regular.ttf"),
                    @"C:\Windows\Fonts\simhei.ttf"
                }.FirstOrDefault(File.Exists);
                var cjkFont = fontPath != null
                    ? PdfFontFactory.CreateFont(fontPath, iText.IO.Font.PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED)
                    : font;
                c.BeginText().SetFontAndSize(cjkFont, 12)
                    .SetTextMatrix(390, 345).ShowText("更改内容：")
                    .SetTextMatrix(390, 315).ShowText("Cust. Order No.：73843958")
                    .SetTextMatrix(390, 290).ShowText("Production Date：26.12.2026")
                    .SetTextMatrix(390, 265).ShowText("Carton No.：1-2到2-2")
                    .SetTextMatrix(390, 240).ShowText("Lot No.：2BXII")
                    .EndText();
            }

            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, options => AppSettings.PitStopSerialOptions = options);
            try
            {
                WriteMetroPdf(matchPdf, "2BXII");
                WriteMetroPdf(mismatchPdf, "2BXI");
                view.Show();

                await presenter.OpenPathAsync(matchPdf, 1);
                var badge = Assert.Single(view.Controls.Find("PitStopPoBadge", true));
                var status = Assert.Single(view.Controls.Find("PitStopStatus", true));
                var copyPoBtn = Assert.IsAssignableFrom<Button>(Assert.Single(view.Controls.Find("PitStopCopyPo", true)));
                Assert.True(badge.Visible);
                Assert.Equal("3项一致", badge.Text);
                Assert.Contains("73843958", status.Text);
                Assert.Contains("26.12.2026", status.Text);
                Assert.Contains("2BXII", status.Text);
                Assert.True(copyPoBtn.Enabled);
                var activeCrossField = typeof(PitStopSerialPresenter).GetField("_activeCrossCheckAlert",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.Null(activeCrossField.GetValue(presenter));

                await presenter.OpenPathAsync(mismatchPdf, 1);
                Assert.Equal("批号 冲突", badge.Text);
                Assert.Contains("批号冲突", status.Text);
                Assert.Contains("2BXI", status.Text);
                Assert.Contains("2BXII", status.Text);
                var openedAlert = Assert.IsType<PitStopCrossCheckAlertForm>(activeCrossField.GetValue(presenter));
                Assert.True(openedAlert.Visible);
            }
            finally
            {
                AppSettings.PitStopSerialOptions = savedOptions;
                if (File.Exists(matchPdf)) File.Delete(matchPdf);
                if (File.Exists(mismatchPdf)) File.Delete(mismatchPdf);
            }
        }

        [UIFact]
        public async Task CrossCheckAlertPopsOnOpenInterceptsSendToMonitorAndAllowsManualConfirmation()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "PitStopCrossAlert_" + Guid.NewGuid().ToString("N"));
            string srcDir = Path.Combine(tempRoot, "src");
            string monDir = Path.Combine(tempRoot, "mon");
            Directory.CreateDirectory(srcDir);
            Directory.CreateDirectory(monDir);
            string pdfPath = Path.Combine(srcDir, "798 HYS000219 4张 固定信息弹窗测试.pdf");
            var savedOptions = AppSettings.PitStopSerialOptions;
            AppSettings.PitStopSerialOptions = new PitStopSerialOptions { AutoTagFirstCodeColor = false, SendToMonitorCopy = false };

            string fontPath = new[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Fonts", "NotoSansSC-Regular.ttf"),
                @"C:\Windows\Fonts\simhei.ttf"
            }.FirstOrDefault(File.Exists);

            using (var doc = new PdfDocument(new PdfWriter(pdfPath)))
            {
                var page = doc.AddNewPage(new iText.Kernel.Geom.PageSize(708, 564));
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var cjkFont = fontPath != null
                    ? PdfFontFactory.CreateFont(fontPath, iText.IO.Font.PdfEncodings.IDENTITY_H, PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED)
                    : font;
                var c = new PdfCanvas(page);
                c.BeginText().SetFontAndSize(font, 10).SetTextMatrix(128, 430).ShowText("XPO Logistics").EndText();
                c.BeginText().SetFontAndSize(font, 8).SetTextMatrix(128, 294).ShowText("Cust. Order No.").EndText();
                c.BeginText().SetFontAndSize(font, 12).SetTextMatrix(128, 274).ShowText("73843958").EndText();
                c.BeginText().SetFontAndSize(font, 8).SetTextMatrix(296, 194).ShowText("Lot No.").EndText();
                c.BeginText().SetFontAndSize(font, 12).SetTextMatrix(296, 178).ShowText("2BXI").EndText();
                c.BeginText().SetFontAndSize(cjkFont, 12)
                    .SetTextMatrix(390, 345).ShowText("更改内容：")
                    .SetTextMatrix(390, 315).ShowText("Cust. Order No.：73843958")
                    .SetTextMatrix(390, 290).ShowText("Carton No.：1-2到2-2")
                    .SetTextMatrix(390, 265).ShowText("Lot No.：2BXII")
                    .SetTextMatrix(390, 240).ShowText("一式两份，白色贴纸")
                    .SetTextMatrix(390, 215).ShowText("尺寸：105*148MM")
                    .EndText();
            }

            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(
                view,
                options => AppSettings.PitStopSerialOptions = options,
                saveInAcrobat: p =>
                {
                    float w = 105f * 72f / 25.4f;
                    float h = 148f * 72f / 25.4f;
                    using var outDoc = new PdfDocument(new PdfWriter(p));
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    foreach (string code in new[] { "1-2", "1-2", "2-2", "2-2" })
                    {
                        var pg = outDoc.AddNewPage(new iText.Kernel.Geom.PageSize(w, h));
                        pg.SetTrimBox(new iText.Kernel.Geom.Rectangle(0, 0, w, h));
                        new PdfCanvas(pg).BeginText().SetFontAndSize(font, 10).SetTextMatrix(20, 40).ShowText(code).EndText();
                    }
                    return new AcrobatDocActionResult { Success = true, DocumentWasOpen = true };
                },
                closeInAcrobat: (_, _) => Task.FromResult(new AcrobatDocActionResult { Success = true, DocumentWasOpen = true }),
                getMonitorDirectory: () => monDir);

            try
            {
                view.Show();
                var activeCrossField = typeof(PitStopSerialPresenter).GetField("_activeCrossCheckAlert",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                var badge = Assert.Single(view.Controls.Find("PitStopPoBadge", true));
                var status = Assert.Single(view.Controls.Find("PitStopStatus", true));

                // 1. 打开原稿时即刻弹出固定信息核对提醒窗
                await presenter.OpenPathAsync(pdfPath, 1);
                var alert1 = Assert.IsType<PitStopCrossCheckAlertForm>(activeCrossField.GetValue(presenter));
                Assert.True(alert1.Visible);
                Assert.Equal("批号 冲突", badge.Text);

                // 2. 点「暂不处理」关闭弹窗
                var dismissBtn = Assert.IsType<AntdUI.Button>(Assert.Single(alert1.Controls.Find("PitStopCrossCheckDismiss", true)));
                dismissBtn.PerformClick();
                Application.DoEvents();
                Assert.Null(activeCrossField.GetValue(presenter));
                Assert.Equal("批号 冲突", badge.Text);

                // 3. 未确认直接点「保存并移至监控」-> 拦截并重新弹窗提醒
                bool blocked = await presenter.SendToMonitorAsync();
                Assert.False(blocked);
                Assert.False(File.Exists(Path.Combine(monDir, Path.GetFileName(pdfPath))));
                var alert2 = Assert.IsType<PitStopCrossCheckAlertForm>(activeCrossField.GetValue(presenter));
                Assert.True(alert2.Visible);

                // 4. 在弹窗里点「确认以此稿继续（已复核）」-> 助手变绿「已人工核对」，再次送监控顺利放行
                var confirmBtn = Assert.IsType<AntdUI.Button>(Assert.Single(alert2.Controls.Find("PitStopCrossCheckConfirmManual", true)));
                confirmBtn.PerformClick();
                Application.DoEvents();
                Assert.Null(activeCrossField.GetValue(presenter));
                Assert.Equal("已人工核对", badge.Text);
                Assert.Contains("已人工确认放行", status.Text);

                bool passed = await presenter.SendToMonitorAsync();
                Assert.True(passed);
                Assert.True(File.Exists(Path.Combine(monDir, Path.GetFileName(pdfPath))));
            }
            finally
            {
                AppSettings.PitStopSerialOptions = savedOptions;
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [UIFact]
        public void EdgeDockCollapsesToHandleAndExpandsOnHoverInsideWorkingArea()
        {
            using var view = new PitStopSerialFloatingForm();
            view.Show();
            Application.DoEvents();

            var handle = Assert.Single(view.Controls.Find("PitStopEdgeHandle", true));
            var card = Assert.Single(view.Controls.Find("PitStopCardContainer", true));

            // 1. 停靠右侧闲置时自动缩成竖向「助手」小耳朵，且完整留在屏幕工作区内不跨副屏
            int expandedWidth = view.ClientSize.Width;
            view.SetDockForTest(PitStopDockEdge.Right, pinned: false);
            Application.DoEvents();
            Assert.True(view.IsEdgeCollapsed);
            Assert.True(handle.Visible);
            Assert.False(card.Visible);
            Assert.True(view.ClientSize.Width < expandedWidth && view.ClientSize.Width <= 60 && view.ClientSize.Height >= 60);
            var rightWork = Screen.FromControl(view).WorkingArea;
            Assert.Equal(rightWork.Right, view.Right);
            Assert.True(rightWork.Contains(view.Bounds));

            // 2. 鼠标移入小耳朵立即滑出完整卡片并紧贴右边缘
            view.EvaluateEdgeDock(cursorInside: true);
            Application.DoEvents();
            Assert.False(view.IsEdgeCollapsed);
            Assert.False(handle.Visible);
            Assert.True(card.Visible);
            Assert.Equal(expandedWidth, view.ClientSize.Width);
            Assert.Equal(rightWork.Right, view.Right);

            // 3. 鼠标移开需连续 3 个检测周期（约 360ms）才缩回，防抖动误收
            view.EvaluateEdgeDock(cursorInside: false);
            Assert.False(view.IsEdgeCollapsed);
            view.EvaluateEdgeDock(cursorInside: false);
            Assert.False(view.IsEdgeCollapsed);
            view.EvaluateEdgeDock(cursorInside: false);
            Assert.True(view.IsEdgeCollapsed);

            // 4. 停靠顶部时缩成横向「助手」小耳朵
            view.SetDockForTest(PitStopDockEdge.Top, pinned: false);
            Application.DoEvents();
            Assert.True(view.IsEdgeCollapsed);
            Assert.True(view.ClientSize.Width >= 70 && view.ClientSize.Height <= 50);
            var topWork = Screen.FromControl(view).WorkingArea;
            Assert.Equal(topWork.Top, view.Top);
        }

        [UIFact]
        public void EdgeDockStaysExpandedWhenConflictQuickReleaseOrSizeMismatchExists()
        {
            using var view = new PitStopSerialFloatingForm();
            view.Show();
            Application.DoEvents();

            view.SetDockForTest(PitStopDockEdge.Right, pinned: false);
            Assert.True(view.IsEdgeCollapsed);

            // 存在两区冲突时：Display 后即使鼠标不在窗内也不自动缩回
            view.Display(new PitStopFloatingDisplayModel
            {
                HasDocument = true,
                SourceLabel = "Acrobat",
                FileName = "conflict.pdf",
                StatusMessage = "批号冲突",
                PoStatus = PitStopPoStatus.Mismatch,
                PageNumber = 1,
                TotalPages = 1
            });
            for (int i = 0; i < 4; i++)
                view.EvaluateEdgeDock(cursorInside: false);
            Assert.False(view.IsEdgeCollapsed);

            // 成品尺寸不符时同样锁定展开
            view.Display(new PitStopFloatingDisplayModel
            {
                HasDocument = true,
                SourceLabel = "Acrobat",
                FileName = "size-bad.pdf",
                StatusMessage = "已就绪",
                PoStatus = PitStopPoStatus.Consistent,
                PageNumber = 1,
                TotalPages = 1
            });
            view.ShowFinishedSize("尺寸不符", "实测 40×40", matches: false);
            for (int i = 0; i < 4; i++)
                view.EvaluateEdgeDock(cursorInside: false);
            Assert.False(view.IsEdgeCollapsed);

            // 一键快速放行按钮可用时同样锁定展开
            view.ShowFinishedSize("出血合格", "实测 49×49", matches: true);
            view.Display(new PitStopFloatingDisplayModel
            {
                HasDocument = true,
                SourceLabel = "Acrobat",
                FileName = "quick-release.pdf",
                StatusMessage = "待一键放行",
                PoStatus = PitStopPoStatus.Consistent,
                CanQuickRelease = true,
                PageNumber = 1,
                TotalPages = 1
            });
            for (int i = 0; i < 4; i++)
                view.EvaluateEdgeDock(cursorInside: false);
            Assert.False(view.IsEdgeCollapsed);

            // 隐患全部消除后恢复移开自动缩回
            view.Display(new PitStopFloatingDisplayModel
            {
                HasDocument = true,
                SourceLabel = "Acrobat",
                FileName = "clean.pdf",
                StatusMessage = "已就绪",
                PoStatus = PitStopPoStatus.Consistent,
                CanQuickRelease = false,
                PageNumber = 1,
                TotalPages = 1
            });
            for (int i = 0; i < 3; i++)
                view.EvaluateEdgeDock(cursorInside: false);
            Assert.True(view.IsEdgeCollapsed);
        }

        [UIFact]
        public void PinButtonSnapsToEdgeTogglesPinnedAndPersistsDockOptions()
        {
            var savedOptions = AppSettings.PitStopSerialOptions;
            AppSettings.PitStopSerialOptions = new PitStopSerialOptions();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, options => AppSettings.PitStopSerialOptions = options);
            try
            {
                view.Show();
                Application.DoEvents();

                var pinButton = Assert.Single(view.Controls.Find("PitStopPinDock", true));
                var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(onClick);

                // 1. 自由模式下点击图钉：自动吸附最近边缘并保存 DockEdge
                Assert.Equal(PitStopDockEdge.None, view.DockEdge);
                onClick.Invoke(pinButton, new object[] { EventArgs.Empty });
                Application.DoEvents();
                Assert.NotEqual(PitStopDockEdge.None, view.DockEdge);
                Assert.False(view.DockPinned);
                Assert.Equal(view.DockEdge, AppSettings.PitStopSerialOptions.DockEdge);
                Assert.False(AppSettings.PitStopSerialOptions.DockPinned);

                // 2. 再次点击图钉：开启常驻钉住，移开鼠标不再缩回并持久化 DockPinned=true
                onClick.Invoke(pinButton, new object[] { EventArgs.Empty });
                Application.DoEvents();
                Assert.True(view.DockPinned);
                Assert.True(AppSettings.PitStopSerialOptions.DockPinned);
                for (int i = 0; i < 4; i++)
                    view.EvaluateEdgeDock(cursorInside: false);
                Assert.False(view.IsEdgeCollapsed);

                // 3. 第三次点击图钉：取消常驻钉住，恢复移开自动缩回
                onClick.Invoke(pinButton, new object[] { EventArgs.Empty });
                Application.DoEvents();
                Assert.False(view.DockPinned);
                Assert.False(AppSettings.PitStopSerialOptions.DockPinned);
                for (int i = 0; i < 3; i++)
                    view.EvaluateEdgeDock(cursorInside: false);
                Assert.True(view.IsEdgeCollapsed);
            }
            finally
            {
                AppSettings.PitStopSerialOptions = savedOptions;
            }
        }

        [UIFact]
        public async Task PresenterStoresBackupInConfiguredBackupDirectoryAndFollowsOptionUpdates()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "PitStop-custom-backup-" + Guid.NewGuid().ToString("N"));
            string backupDir1 = Path.Combine(tempRoot, "BackupA");
            string backupDir2 = Path.Combine(tempRoot, "BackupB");
            string pdf1 = Path.Combine(tempRoot, "sample1.pdf");
            string pdf2 = Path.Combine(tempRoot, "sample2.pdf");
            Directory.CreateDirectory(tempRoot);

            var savedOptions = AppSettings.PitStopSerialOptions;
            AppSettings.PitStopSerialOptions = new PitStopSerialOptions { BackupDirectory = backupDir1 };

            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, options => AppSettings.PitStopSerialOptions = options);
            try
            {
                void WriteSamplePdf(string path, string text)
                {
                    using var doc = new PdfDocument(new PdfWriter(path));
                    var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                    new PdfCanvas(doc.AddNewPage()).BeginText().SetFontAndSize(font, 10)
                        .MoveText(40, 500).ShowText(text).EndText();
                }

                WriteSamplePdf(pdf1, "SERIAL: AB0001-AB0002");
                WriteSamplePdf(pdf2, "SERIAL: CD0001-CD0002");

                await presenter.OpenPathAsync(pdf1, 1);
                string firstBackup = presenter.CurrentBackupPath;
                Assert.False(string.IsNullOrEmpty(firstBackup));
                Assert.True(File.Exists(firstBackup));
                Assert.Equal(Path.GetFullPath(backupDir1), Path.GetFullPath(Path.GetDirectoryName(firstBackup)));

                // 运行中动态改配新备份目录，读取新稿件立即生效且旧备份自动清理
                presenter.ApplyOptions(new PitStopSerialOptions { BackupDirectory = backupDir2 });
                await presenter.OpenPathAsync(pdf2, 1);
                string secondBackup = presenter.CurrentBackupPath;
                Assert.False(string.IsNullOrEmpty(secondBackup));
                Assert.True(File.Exists(secondBackup));
                Assert.Equal(Path.GetFullPath(backupDir2), Path.GetFullPath(Path.GetDirectoryName(secondBackup)));
                Assert.False(File.Exists(firstBackup));
            }
            finally
            {
                AppSettings.PitStopSerialOptions = savedOptions;
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [UIFact]
        public void CrossCheckAlertForm_FitsAllCardsAndBottomButtonsWithoutCrushingHeight()
        {
            var context = new PitStopCrossCheckAlertContext
            {
                Title = "PitStop 固定信息核对提醒 - 正文未读到文字",
                Banner = "说明区检出固定信息，但正文未读到文字（可能已转曲或暂留空白），请目视或框选核对！",
                FileName = "897 HYS000037 75张 MGB-568 GTO2002 QTO-360石英炉外箱贴.pdf",
                EffectiveStatus = PitStopPoStatus.SingleSideOnly,
                Items = new[]
                {
                    new PitStopInfoFieldCheckResult
                    {
                        FieldName = "PO",
                        Status = PitStopPoStatus.SingleSideOnly,
                        BodyValues = Array.Empty<string>(),
                        InstructionValues = new[] { "90001234" },
                        HasDetected = true
                    },
                    new PitStopInfoFieldCheckResult
                    {
                        FieldName = "生产日期",
                        Status = PitStopPoStatus.Consistent,
                        BodyValues = new[] { "08.01.2027" },
                        InstructionValues = new[] { "08.01.2027" },
                        HasDetected = true
                    },
                    new PitStopInfoFieldCheckResult
                    {
                        FieldName = "批号",
                        Status = PitStopPoStatus.SingleSideOnly,
                        BodyValues = Array.Empty<string>(),
                        InstructionValues = new[] { "2CI" },
                        HasDetected = true
                    }
                }
            };

            using var alert = new PitStopCrossCheckAlertForm(context);
            alert.Show();
            Application.DoEvents();

            var confirmBtn = Assert.Single(alert.Controls.Find("PitStopCrossCheckConfirmManual", true));
            var btnBottomInClient = alert.PointToClient(confirmBtn.Parent.PointToScreen(
                new Point(confirmBtn.Left, confirmBtn.Bottom))).Y;

            // 弹窗高度必须完整容纳全部 3 张卡片、提示条与底部操作按钮，不可再被压扁到 220px
            Assert.True(alert.ClientSize.Height > 320, $"弹窗高度过小：{alert.ClientSize.Height}");
            Assert.True(btnBottomInClient <= alert.ClientSize.Height,
                $"底部按钮被截断：按钮底边 {btnBottomInClient} > 客户区高度 {alert.ClientSize.Height}");
        }
    }
}
