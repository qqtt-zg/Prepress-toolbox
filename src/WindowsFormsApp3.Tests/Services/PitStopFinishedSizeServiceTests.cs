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
    public sealed class PitStopFinishedSizeServiceTests
    {
        [Theory]
        [InlineData("一式一份，尺寸：28*5MM，白色贴纸", 28f, 5f)]
        [InlineData("铭牌尺寸：70×40mm，条码尺寸：30*8MM", 70f, 40f)]
        [InlineData("条码尺寸为：69*27MM，框内条码尺寸：62*18MM", 69f, 27f)]
        [InlineData("成品尺寸：２．８×０．５厘米", 28f, 5f)]
        public void ReadsLabeledSizeAndPrefersFinishedProduct(string text, float width, float height)
        {
            Assert.Equal(new SizeF(width, height), PitStopFinishedSizeService.FindExpectedSize(new[] { text }));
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
        public async Task SavedSizeUpdatesFromTheSameFileWithoutRefreshingTheJob()
        {
            string original = TempPdf();
            string replacement = TempPdf();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { });
            var size = Assert.Single(view.Controls.Find("PitStopFinishedSize", true));
            var click = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                WritePage(original);
                await presenter.OpenPathAsync(original, 1);
                using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
                {
                    var applied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    timer.Tick += (_, _) =>
                    {
                        var form = Application.OpenForms.OfType<PitStopFinishedSizeForm>().FirstOrDefault();
                        if (form == null)
                            return;
                        timer.Stop();
                        form.Controls.Find("PitStopTargetWidth", true).Single().Text = "28";
                        form.Controls.Find("PitStopTargetHeight", true).Single().Text = "5";
                        click.Invoke(form.Controls.Find("PitStopApplySize", true).Single(), new object[] { EventArgs.Empty });
                        applied.TrySetResult(true);
                    };
                    timer.Start();
                    click.Invoke(size, new object[] { EventArgs.Empty });
                    Assert.Same(applied.Task, await Task.WhenAny(applied.Task, Task.Delay(3000)));
                    await Task.Yield();
                }
                Assert.Equal("尺寸待核", size.Text);

                view.Show();
                Assert.True(view.Visible && view.CanCheckFinishedSize);
                WritePage(replacement, 28, 5);
                File.Replace(replacement, original, null);
                var deadline = DateTime.UtcNow.AddSeconds(4);
                while (size.Text != "尺寸一致" && DateTime.UtcNow < deadline)
                {
                    Application.DoEvents();
                    await Task.Delay(25);
                }
                Assert.Equal("尺寸一致", size.Text);
                view.Hide();

                foreach (var sample in new[] { (31f, 8f, "出血合格"), (32f, 9f, "出血合格"), (31f, 9f, "尺寸不符") })
                {
                    WritePage(replacement, sample.Item1, sample.Item2);
                    File.Replace(replacement, original, null);
                    await presenter.RecheckSavedSizeAsync();
                    await presenter.RecheckSavedSizeAsync();
                    Assert.Equal(sample.Item3, size.Text);
                }
            }
            finally
            {
                File.Delete(original);
                File.Delete(replacement);
            }
        }

        [UIFact]
        public async Task SavedPageCountUsesTheSerialRangeAndRetainsItWhenTheOriginalTextIsGone()
        {
            string original = TempPdf();
            string replacement = TempPdf();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { }, checkLinkedDocumentState: (_, _) => AcrobatLinkedDocState.Active);
            var check = Assert.Single(view.Controls.Find("PitStopFinishedSize", true));
            try
            {
                WritePage(original, serialText: "SERIAL: AA0051-AA0053");
                await presenter.OpenPathAsync(original, 1);
                Assert.Equal("页数待核", check.Text);
                view.Show();

                WritePage(replacement, pages: 2);
                File.Replace(replacement, original, null);
                await WaitForStatusAsync(check, "页数不符");

                WritePage(replacement, pages: 3);
                File.Replace(replacement, original, null);
                await WaitForStatusAsync(check, "页数一致");

                await presenter.OpenPathAsync(original, 1);
                Assert.Equal("页数一致", check.Text);

                WritePage(replacement, pages: 2);
                await presenter.OpenPathAsync(replacement, 1);
                Assert.Equal("尺寸待核", check.Text);
            }
            finally
            {
                File.Delete(original);
                File.Delete(replacement);
            }
        }

        [StaFact]
        public void PageCountOverrideWorksWithoutSettingDimensions()
        {
            using var form = new PitStopFinishedSizeForm("页数 预期 48 页", expected: null, manualPages: null);
            var pages = Assert.Single(form.Controls.Find("PitStopTargetPages", true));
            var apply = Assert.Single(form.Controls.Find("PitStopApplySize", true));
            var click = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);

            pages.Text = "0";
            click.Invoke(apply, new object[] { EventArgs.Empty });
            Assert.Equal(DialogResult.None, form.DialogResult);

            pages.Text = "96";
            click.Invoke(apply, new object[] { EventArgs.Empty });
            Assert.Equal(DialogResult.OK, form.DialogResult);
            Assert.Equal(96, form.TargetPages);
            Assert.Null(form.Target);
        }

        [UIFact]
        public async Task SavedPagesMayUseOnePagePerCodeOrOnePagePerCopy()
        {
            string original = TempPdf();
            string replacement = TempPdf();
            using var view = new PitStopSerialFloatingForm();
            using var presenter = new PitStopSerialPresenter(view, _ => { }, checkLinkedDocumentState: (_, _) => AcrobatLinkedDocState.Active);
            var check = Assert.Single(view.Controls.Find("PitStopFinishedSize", true));
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PitStopSerialPresenter);
            try
            {
                WritePage(original);
                await presenter.OpenPathAsync(original, 1);
                type.GetField("_ocrSerial", flags).SetValue(presenter, "SERIAL: AA0001-AA0060\n一式两份");
                type.GetMethod("RefreshAnalysis", flags).Invoke(presenter, null);
                string Details() => (string)type.GetMethod("GetSavedPageCountDetails", flags)
                    .Invoke(presenter, new object[] { null });
                Assert.Contains("允许 60 或 120 页", Details());

                async Task SaveAsync(int pages)
                {
                    WritePage(replacement, pages: pages);
                    File.Replace(replacement, original, null);
                    await presenter.RecheckSavedSizeAsync();
                    await presenter.RecheckSavedSizeAsync();
                }

                await SaveAsync(120);
                Assert.Equal("页数一致", check.Text);
                Assert.Contains("每号 2 页", Details());
                await presenter.OpenPathAsync(original, 1);
                Assert.Contains("每号 2 页", Details());

                await SaveAsync(60);
                Assert.Equal("页数一致", check.Text);
                Assert.Contains("每号 1 页", Details());

                await SaveAsync(119);
                Assert.Equal("页数不符", check.Text);

                type.GetField("_manualTargetPages", flags).SetValue(presenter, 120);
                await SaveAsync(60);
                Assert.Equal("页数不符", check.Text);
                Assert.Contains("预期 120 页（手动）", Details());
            }
            finally
            {
                File.Delete(original);
                File.Delete(replacement);
            }
        }

        private static async Task WaitForStatusAsync(Control button, string expected)
        {
            var deadline = DateTime.UtcNow.AddSeconds(4);
            while (button.Text != expected && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                await Task.Delay(25);
            }
            Assert.Equal(expected, button.Text);
        }

        private static string TempPdf() => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");

        private static void WritePage(string path, float widthMm = 0, float heightMm = 0,
            int pages = 1, string serialText = null)
        {
            using var pdf = new PdfDocument(new PdfWriter(path));
            var page = pdf.AddNewPage(new PageSize(200, 100));
            if (widthMm > 0 && heightMm > 0)
                page.SetTrimBox(new PdfRectangle(0, 0, widthMm * 72 / 25.4f, heightMm * 72 / 25.4f));
            else
                page.GetPdfObject().Remove(PdfName.TrimBox);
            if (serialText != null)
            {
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                new PdfCanvas(page).BeginText().SetFontAndSize(font, 10).MoveText(20, 50).ShowText(serialText).EndText();
            }
            for (int index = 1; index < pages; index++)
                pdf.AddNewPage(new PageSize(200, 100));
        }
    }
}
