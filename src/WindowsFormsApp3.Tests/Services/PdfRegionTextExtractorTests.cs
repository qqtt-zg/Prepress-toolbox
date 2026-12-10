using System;
using System.IO;
using System.Linq;
using System.Text;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Extgstate;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class PdfRegionTextExtractorTests : IDisposable
    {
        private readonly string _path = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "PitStop-" + Guid.NewGuid().ToString("N") + ".pdf");

        [Theory]
        [InlineData(0)]
        [InlineData(90)]
        [InlineData(180)]
        [InlineData(270)]
        public void ReadsSelectedPageWithinVisibleCropAndIgnoresInvisibleText(int rotation)
        {
            using (var pdf = new PdfDocument(new PdfWriter(_path)))
            {
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                Draw(new PdfCanvas(pdf.AddNewPage()), font, "WRONG-PAGE", 60, 210);

                var page = pdf.AddNewPage(new PageSize(300, 300));
                page.SetCropBox(new Rectangle(50, 50, 200, 180));
                page.SetRotation(rotation);
                var canvas = new PdfCanvas(page);
                Draw(canvas, font, "PO: ", 60, 210);
                Draw(canvas, font, "123-UK", 83, 210);
                Draw(canvas, font, "OUTSIDE", 50, 260);
                Draw(canvas, font, "INVISIBLE", 60, 190, 3);
                canvas.SaveState();
                canvas.SetExtGState(new PdfExtGState().SetFillOpacity(0));
                Draw(canvas, font, "TRANSPARENT", 60, 170);
                canvas.RestoreState();
                Draw(canvas, font, "SERIAL: AA0001-AA0003", 60, 110);
            }

            var result = PdfRegionTextExtractor.Read(_path, 2);
            Assert.Equal(2, result.TotalPages);
            Assert.Equal(2, result.PageNumber);
            Assert.Equal(2, result.Lines.Count);
            var po = Assert.Single(result.Lines, line => line.Text == "PO: 123-UK");
            Assert.InRange(po.Bounds.Left, 0, 1);
            Assert.InRange(po.Bounds.Bottom, 0, 1);
            if (rotation == 0)
            {
                Assert.InRange(po.Bounds.Left, 0.049f, 0.051f);
                Assert.InRange(po.Bounds.Top, 0.06f, 0.09f);
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => PdfRegionTextExtractor.Read(_path, 3));
        }

        private static void Draw(PdfCanvas canvas, PdfFont font, string value, int x, int y, int mode = 0)
        {
            canvas.BeginText().SetFontAndSize(font, 10).SetTextRenderingMode(mode)
                .MoveText(x, y).ShowText(value).EndText();
        }

        [Theory]
        [InlineData("-", -1f, 0f, true)]
        [InlineData("-", -1f, 0.2f, true)]
        [InlineData("-", -1f, -0.2f, true)]
        [InlineData("~", -1f, 0f, true)]
        [InlineData("-", -3f, 0f, false)]
        [InlineData("-", 50f, 0f, false)]
        [InlineData("-", -1f, -8f, false)]
        public void JoinsSplitSerialOnlyWhenFragmentsContinueTheSameBaseline(string separator, float gap, float verticalOffset,
            bool shouldJoin)
        {
            const float fontSize = 15;
            const float left = 40;
            const float baseline = 180;
            const string leading = "S/N.: GWL2000A";
            string middle = "2BXII5283V1" + separator;
            const string secondPrefix = "GWL2000A";
            const string digit = "2";
            const string trailing = "BXII5322V1";
            using (var pdf = new PdfDocument(new PdfWriter(_path)))
            {
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var digitFont = PdfFontFactory.CreateFont(StandardFonts.COURIER);
                var canvas = new PdfCanvas(pdf.AddNewPage(new PageSize(630, 300)));
                float middleLeft = left + font.GetWidth(leading, fontSize) + gap;
                float secondLeft = middleLeft + font.GetWidth(middle, fontSize);
                float digitLeft = secondLeft + font.GetWidth(secondPrefix, fontSize) + gap;
                float trailingLeft = digitLeft + digitFont.GetWidth(digit, fontSize);
                canvas.BeginText().SetFontAndSize(font, fontSize).MoveText(left, baseline).ShowText(leading).EndText();
                canvas.BeginText().SetFontAndSize(font, fontSize)
                    .MoveText(middleLeft, baseline + verticalOffset).ShowText(middle).EndText();
                canvas.BeginText().SetFontAndSize(font, fontSize)
                    .MoveText(secondLeft, baseline + verticalOffset).ShowText(secondPrefix).EndText();
                canvas.BeginText().SetFontAndSize(digitFont, fontSize)
                    .MoveText(digitLeft, baseline + verticalOffset).ShowText(digit).EndText();
                canvas.BeginText().SetFontAndSize(font, fontSize)
                    .MoveText(trailingLeft, baseline + verticalOffset).ShowText(trailing).EndText();
            }

            var page = PdfRegionTextExtractor.Read(_path, 1);
            string text = string.Join("\n", page.Lines.Select(line => line.Text));
            var result = PitStopSerialParserService.ParseSerial(text, orderQuantity: 40);
            if (shouldJoin)
            {
                Assert.Equal(leading + middle + secondPrefix + digit + trailing, Assert.Single(page.Lines).Text);
                Assert.Equal("GWL2000A2BXII5283V1", result.FirstCode);
                Assert.Equal(result.FirstCode, result.CopyableFirstCode);
                Assert.Equal("GWL2000A2BXII5322V1", result.LastCode);
                Assert.Equal(40, result.Selected.Count);
                Assert.Equal("GWL2000A2BXII%Page Number;padding=4;offset=5282%V1",
                    result.Selected.BuildTemplate("%Page Number%", 1));
            }
            else
            {
                Assert.NotNull(result.Warning);
                Assert.Null(result.FirstCode);
                Assert.Null(result.CopyableFirstCode);
                Assert.Null(result.LastCode);
                Assert.Null(result.Selected);
            }
        }

        public void Dispose()
        {
            File.Delete(_path);
        }

        [Fact]
        public void PdfCropMapsVisibleNormalizedBoxToPhysicalPixelsAt400Dpi()
        {
            var crop = PitStopPdfCropRenderer.PixelArea(new System.Drawing.SizeF(72, 144),
                new System.Drawing.RectangleF(0.25f, 0.5f, 0.5f, 0.25f), 400);
            Assert.Equal(new System.Drawing.Rectangle(100, 400, 200, 200), crop);
        }

        [Fact]
        public void PopplerFallbackKeepsSelectedPageAndMarksRecoveredTextForReview()
        {
            var expected = new PitStopPdfPageText(2, 3, new System.Drawing.SizeF(200, 100),
                Array.Empty<PitStopPdfTextLine>());
            string xml = "<!DOCTYPE html SYSTEM 'https://invalid.example/dtd'>" +
                "<html xmlns='http://www.w3.org/1999/xhtml'><doc><page width='200' height='100'>" +
                "<line xMin='20' yMin='10' xMax='100' yMax='25'><word>PO:</word><word>5199272-UK</word></line>" +
                "<line xMin='-2' yMin='30' xMax='180' yMax='40'><word>outside</word></line>" +
                "</page></doc></html>";
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            var result = PitStopPopplerTextReader.ReadLayout(stream, expected);
            Assert.Equal(2, result.PageNumber);
            Assert.Equal(3, result.TotalPages);
            Assert.True(result.IsPopplerFallback);
            var line = Assert.Single(result.Lines);
            Assert.Equal("PO: 5199272-UK", line.Text);
            Assert.Equal(0.1f, line.Bounds.Top);
        }

        [Fact]
        public void ReplacingFileWithSameLengthAndTimestampChangesItsIdentity()
        {
            string replacement = _path + ".replacement";
            try
            {
                File.WriteAllText(_path, "AAAA");
                File.WriteAllText(replacement, "BBBB");
                DateTime writeTime = File.GetLastWriteTimeUtc(_path);
                var before = PitStopPdfFileIdentity.Read(_path);
                File.Replace(replacement, _path, null);
                File.SetLastWriteTimeUtc(_path, writeTime);
                var after = PitStopPdfFileIdentity.Read(_path);
                Assert.Equal(before.Length, after.Length);
                Assert.Equal(before.WriteTime, after.WriteTime);
                Assert.NotEqual(0UL, before.FileId);
                Assert.NotEqual(before.FileId, after.FileId);
            }
            finally
            {
                File.Delete(replacement);
            }
        }

        [Fact]
        public void ExtractsProductSerialFontAndScaledSizeWhileIgnoringInstructionArea()
        {
            using (var pdf = new PdfDocument(new PdfWriter(_path)))
            {
                var bodyLabelFont = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
                var bodySerialFont = PdfFontFactory.CreateFont(StandardFonts.COURIER_BOLD);
                var instructionFont = PdfFontFactory.CreateFont(StandardFonts.TIMES_ROMAN);

                var page = pdf.AddNewPage(new PageSize(400, 400));
                var canvas = new PdfCanvas(page);

                // 成品区（页面上半部分）：标签 9pt，原流水号使用 CTM 2x * 3.25pt = 6.5pt（测试缩放矩阵还原真实字号）
                canvas.BeginText().SetFontAndSize(bodyLabelFont, 9f).MoveText(40, 320).ShowText("S/N: ").EndText();
                canvas.SaveState();
                canvas.ConcatMatrix(2, 0, 0, 2, 0, 0);
                canvas.BeginText().SetFontAndSize(bodySerialFont, 3.25f)
                    .MoveText(35, 160).ShowText("DA396UK02050127009999").EndText();
                canvas.RestoreState();

                // 底部更改说明区（页面下半部分，锚点行 + 12pt 不同字体）
                canvas.BeginText().SetFontAndSize(instructionFont, 12f)
                    .MoveText(40, 110).ShowText("CHANGE_NOTE").EndText();
                canvas.BeginText().SetFontAndSize(instructionFont, 12f)
                    .MoveText(40, 85).ShowText("SERIAL: DA396UK02050127000001-DA396UK02050127000200").EndText();
            }

            var pageText = PdfRegionTextExtractor.Read(_path, 1);
            string fullText = string.Join("\n", System.Linq.Enumerable.Select(pageText.Lines, l => l.Text));
            var serial = PitStopSerialParserService.ParseSerial(fullText);
            var style = PitStopSerialParserService.FindProductSerialStyle(
                pageText.Lines, serial, System.Drawing.RectangleF.Empty, System.Drawing.RectangleF.Empty,
                new[] { "CHANGE_NOTE", "更改内容", "流水号编辑" });

            Assert.NotNull(style);
            Assert.True(style.HasStyle);
            Assert.True(style.IsFromProductArea);
            Assert.False(style.IsOutlinedOrMissing);
            Assert.Equal("Courier-Bold", style.FontName);
            Assert.NotNull(style.FontSizePt);
            Assert.InRange(style.FontSizePt.Value, 6.4f, 6.6f);
            Assert.Equal("DA396UK02050127009999", style.MatchedText);
        }

        [Fact]
        public void NarrowFontMetricsDoNotInflateRenderedFontSize()
        {
            string fixture = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "Fixtures", "PitStop", "NarrowFont-10pt.pdf");
            var page = PdfRegionTextExtractor.Read(fixture, 1);
            var span = Assert.Single(Assert.Single(page.Lines).Spans);
            Assert.Equal("AuditNarrow-Regular", span.FontName);
            Assert.Equal(10f, span.FontSizePt);
        }

        [Fact]
        public void MarksOutlinedOrMissingWhenProductAreaHasNoPlainSerialText()
        {
            using (var pdf = new PdfDocument(new PdfWriter(_path)))
            {
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var page = pdf.AddNewPage(new PageSize(400, 400));
                var canvas = new PdfCanvas(page);

                // 成品区只有型号，流水号已转曲（无文字层）
                canvas.BeginText().SetFontAndSize(font, 8f).MoveText(40, 320).ShowText("MODEL NO.: DA396-02").EndText();
                // 底部说明区有锚点与范围
                canvas.BeginText().SetFontAndSize(font, 11f)
                    .MoveText(40, 110).ShowText("CHANGE_NOTE").EndText();
                canvas.BeginText().SetFontAndSize(font, 11f)
                    .MoveText(40, 80).ShowText("SERIAL: AA0051-AA0053").EndText();
            }

            var pageText = PdfRegionTextExtractor.Read(_path, 1);
            string fullText = string.Join("\n", System.Linq.Enumerable.Select(pageText.Lines, l => l.Text));
            var serial = PitStopSerialParserService.ParseSerial(fullText);
            var style = PitStopSerialParserService.FindProductSerialStyle(
                pageText.Lines, serial, System.Drawing.RectangleF.Empty, System.Drawing.RectangleF.Empty,
                new[] { "CHANGE_NOTE", "流水号编辑" });

            Assert.NotNull(style);
            Assert.False(style.HasStyle);
            Assert.True(style.IsOutlinedOrMissing);
        }

        [Fact]
        public void StitchesSplitProductSerialFragmentsAndFallsBackToProductSerialLabel()
        {
            // 1) 同行被拆成两段的成品区流水号（模拟 HYS002366 铭牌）
            var splitLines = new[]
            {
                new PitStopPdfTextLine("JN091UK01", new System.Drawing.RectangleF(0.39f, 0.26f, 0.04f, 0.015f),
                    new[] { new PitStopPdfTextSpan("JN091UK01", new System.Drawing.RectangleF(0.39f, 0.26f, 0.04f, 0.015f), "ArialMT", 7f) }),
                new PitStopPdfTextLine("100127000001", new System.Drawing.RectangleF(0.435f, 0.26f, 0.055f, 0.015f),
                    new[] { new PitStopPdfTextSpan("100127000001", new System.Drawing.RectangleF(0.435f, 0.26f, 0.055f, 0.015f), "ArialMT", 7f) }),
                new PitStopPdfTextLine("更改内容：", new System.Drawing.RectangleF(0.24f, 0.56f, 0.09f, 0.02f),
                    new[] { new PitStopPdfTextSpan("更改内容：", new System.Drawing.RectangleF(0.24f, 0.56f, 0.09f, 0.02f), "MicrosoftYaHeiRegular", 15f) }),
                new PitStopPdfTextLine("JN091UK01100127000001-JN091UK01100127000048", new System.Drawing.RectangleF(0.24f, 0.65f, 0.50f, 0.02f),
                    new[] { new PitStopPdfTextSpan("JN091UK01100127000001-JN091UK01100127000048", new System.Drawing.RectangleF(0.24f, 0.65f, 0.50f, 0.02f), "MicrosoftYaHeiRegular", 15f) })
            };
            var serial = PitStopSerialParserService.ParseSerial("JN091UK01100127000001-JN091UK01100127000048");
            var splitStyle = PitStopSerialParserService.FindProductSerialStyle(
                splitLines, serial, System.Drawing.RectangleF.Empty, System.Drawing.RectangleF.Empty, new[] { "更改内容" });

            Assert.NotNull(splitStyle);
            Assert.True(splitStyle.HasStyle);
            Assert.True(splitStyle.IsFromProductArea);
            Assert.Equal("ArialMT", splitStyle.FontName);
            Assert.Equal(7f, splitStyle.FontSizePt);

            // 2) 成品区仅保留 Serial No.: 标签（模拟 HYS002417 彩盒贴纸）
            var labelOnlyLines = new[]
            {
                new PitStopPdfTextLine("Serial No.:", new System.Drawing.RectangleF(0.37f, 0.19f, 0.06f, 0.02f),
                    new[] { new PitStopPdfTextSpan("Serial No.:", new System.Drawing.RectangleF(0.37f, 0.19f, 0.06f, 0.02f), "ArialMT", 10f) }),
                new PitStopPdfTextLine("更改内容：", new System.Drawing.RectangleF(0.06f, 0.48f, 0.12f, 0.02f),
                    new[] { new PitStopPdfTextSpan("更改内容：", new System.Drawing.RectangleF(0.06f, 0.48f, 0.12f, 0.02f), "MicrosoftYaHeiRegular", 20f) })
            };
            var labelStyle = PitStopSerialParserService.FindProductSerialStyle(
                labelOnlyLines, serial, System.Drawing.RectangleF.Empty, System.Drawing.RectangleF.Empty, new[] { "更改内容" });

            Assert.NotNull(labelStyle);
            Assert.True(labelStyle.HasStyle);
            Assert.True(labelStyle.IsFromProductArea);
            Assert.Equal("ArialMT", labelStyle.FontName);
            Assert.Equal(10f, labelStyle.FontSizePt);
        }

        [Fact]
        public void PopplerLayoutAllowsTinyEdgeOverflowAndOfflineOcrExtractsLastJsonLine()
        {
            string xml = @"<flow><page width=""100"" height=""50"">
                <line xMin=""-0.01"" yMin=""0.0"" xMax=""100.02"" yMax=""10.0"">
                    <word>S/N:AA0001-AA0010</word>
                </line>
            </page></flow>";
            var expected = new PitStopPdfPageText(1, 1, new System.Drawing.SizeF(100, 50), System.Array.Empty<PitStopPdfTextLine>());
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
            var recovered = PitStopPopplerTextReader.ReadLayout(stream, expected);

            Assert.Single(recovered.Lines);
            Assert.Equal("S/N:AA0001-AA0010", recovered.Lines[0].Text);
            Assert.InRange(recovered.Lines[0].Bounds.Left, 0f, 1f);
            Assert.InRange(recovered.Lines[0].Bounds.Right, 0f, 1f);

            string noisyStdout = "[onnxruntime warning] init ok\n{\"requestNonce\":\"abc\",\"lines\":[{\"text\":\"AA0001\"}]}\n";
            Assert.Equal("{\"requestNonce\":\"abc\",\"lines\":[{\"text\":\"AA0001\"}]}",
                PitStopOfflineOcrService.ExtractLastJsonLine(noisyStdout));

            Assert.Throws<System.ArgumentException>(() =>
                PitStopPdfCropRenderer.PixelArea(new System.Drawing.SizeF(100, 100),
                    new System.Drawing.RectangleF(1f, 0.2f, 0.00005f, 0.2f), 400));
        }

        [Fact]
        public void Keeps180DegreeRotatedTextFragmentsOnTheSameLine()
        {
            using (var pdf = new PdfDocument(new PdfWriter(_path)))
            {
                var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
                var page = pdf.AddNewPage(new PageSize(400, 200));
                var canvas = new PdfCanvas(page);
                // 两次绘制轻微不同正负零方向向量的 180° 倒置文本片段
                canvas.BeginText().SetFontAndSize(font, 10f)
                    .SetTextMatrix(-1f, 0.0001f, -0.0001f, -1f, 300, 100).ShowText("SERIAL: ").EndText();
                canvas.BeginText().SetFontAndSize(font, 10f)
                    .SetTextMatrix(-1f, -0.0001f, 0.0001f, -1f, 256, 100).ShowText("AA0051-AA0053").EndText();
            }

            var pageText = PdfRegionTextExtractor.Read(_path, 1);
            Assert.Single(pageText.Lines);
            Assert.Equal("SERIAL: AA0051-AA0053", pageText.Lines[0].Text);
        }

        [Fact]
        public void ExtractsCharSpacingFromExplicitTcTjArrayCtmScaleAndSplitCorelGlyphs()
        {
            using (var pdf = new PdfDocument(new PdfWriter(_path)))
            {
                var bold = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
                var page = pdf.AddNewPage(new PageSize(500, 500));
                var canvas = new PdfCanvas(page);

                // 1) PitStop 风格：显式 0.44 Tc，8.8 pt
                canvas.BeginText()
                    .SetFontAndSize(bold, 8.8f)
                    .SetCharacterSpacing(0.44f)
                    .MoveText(40, 440)
                    .ShowText("25391270462100001")
                    .EndText();

                // 2) CorelDRAW 风格：Tc=0，但逐字用 5.50 TD 定位（9pt Helvetica-Bold 数字宽 5.004pt，实际字距 +0.50pt）
                string digits = "25391270462100001";
                canvas.BeginText()
                    .SetFontAndSize(bold, 9f)
                    .SetCharacterSpacing(0f)
                    .MoveText(40, 380);
                for (int i = 0; i < digits.Length; i++)
                {
                    if (i > 0)
                        canvas.MoveText(5.50f, 0f);
                    canvas.ShowText(digits.Substring(i, 1));
                }
                canvas.EndText();

                // 3) CTM 2x 缩放 + 0.22 Tc => 页面实际字距 0.44 pt
                canvas.SaveState();
                canvas.ConcatMatrix(2, 0, 0, 2, 0, 0);
                canvas.BeginText()
                    .SetFontAndSize(bold, 4.5f)
                    .SetCharacterSpacing(0.22f)
                    .MoveText(20, 160)
                    .ShowText("AA0001")
                    .EndText();
                canvas.RestoreState();

                // 4) 负字距收紧：-0.25 Tc
                canvas.BeginText()
                    .SetFontAndSize(bold, 10f)
                    .SetCharacterSpacing(-0.25f)
                    .MoveText(40, 260)
                    .ShowText("BB0001")
                    .EndText();

                // 5) 默认零字距：Tc=0
                canvas.BeginText()
                    .SetFontAndSize(bold, 10f)
                    .SetCharacterSpacing(0f)
                    .MoveText(40, 200)
                    .ShowText("CC0001")
                    .EndText();

                // 6) Illustrator TJ 数组：每字间 -56/1000 em @ 9pt => +0.504 pt
                var tjArray = new PdfArray();
                string tjDigits = "98765432";
                for (int i = 0; i < tjDigits.Length; i++)
                {
                    if (i > 0)
                        tjArray.Add(new PdfNumber(-56));
                    tjArray.Add(new PdfString(tjDigits.Substring(i, 1)));
                }
                canvas.BeginText()
                    .SetFontAndSize(bold, 9f)
                    .SetCharacterSpacing(0f)
                    .MoveText(40, 140)
                    .ShowText(tjArray)
                    .EndText();
            }

            var pageText = PdfRegionTextExtractor.Read(_path, 1);
            Assert.Equal(6, pageText.Lines.Count);

            Assert.Equal(0.44f, pageText.Lines[0].Spans[0].CharSpacingPt);
            Assert.Equal(0.5f, pageText.Lines[1].Spans[0].CharSpacingPt);
            Assert.Equal(0.44f, pageText.Lines[2].Spans[0].CharSpacingPt);
            Assert.Equal(-0.25f, pageText.Lines[3].Spans[0].CharSpacingPt);
            Assert.Equal(0f, pageText.Lines[4].Spans[0].CharSpacingPt);
            Assert.Equal(0.5f, pageText.Lines[5].Spans[0].CharSpacingPt);
        }
    }
}
