using System;
using System.Drawing;
using System.IO;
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
using Xunit;

namespace WindowsFormsApp3.Tests.Forms
{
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

        [StaFact]
        public void ReadAndCaptureButtonsDispatchTheirOwnCommands()
        {
            using var view = new PitStopSerialFloatingForm();
            var read = Assert.Single(view.Controls.Find("PitStopReadAcrobat", true));
            var capture = Assert.Single(view.Controls.Find("PitStopCaptureOcr", true));
            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            PitStopHelperCommand? dispatched = null;
            view.Command += command => dispatched = command;

            onClick.Invoke(read, new object[] { EventArgs.Empty });
            Assert.Equal(PitStopHelperCommand.ReadAcrobat, dispatched);
            onClick.Invoke(capture, new object[] { EventArgs.Empty });
            Assert.Equal(PitStopHelperCommand.CaptureOcr, dispatched);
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

            Assert.InRange(compact.Width * 96 / view.DeviceDpi, 280, 360);
            Assert.InRange(compact.Height * 96 / view.DeviceDpi, 75, 130);
            Assert.InRange(read.Height * 96 / view.DeviceDpi, 20, 25);
            Assert.Same(read.Parent, capture.Parent);
            Assert.Same(read.Parent, copy.Parent);

            onClick.Invoke(details, new object[] { EventArgs.Empty });
            Assert.Equal("收起", details.Text);
            Assert.Equal(compact.Width, view.ClientSize.Width);
            Assert.True(view.ClientSize.Height > compact.Height);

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
                    canvas.BeginText().SetFontAndSize(bold, 6.5f)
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
    }
}
