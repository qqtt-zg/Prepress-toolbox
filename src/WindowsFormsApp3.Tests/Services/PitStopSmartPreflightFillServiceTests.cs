using System.Collections.Generic;
using System.Windows;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class PitStopSmartPreflightFillServiceTests
    {
        [Theory]
        [InlineData("Enfocus 智能预检", true)]
        [InlineData("Enfocus Smart Preflight", true)]
        [InlineData("动作列表", false)]
        [InlineData("Enfocus 动作列表编辑器 - QA", false)]
        [InlineData("", false)]
        public void DetectsSmartPreflightDialogTitles(string title, bool expected)
        {
            Assert.Equal(expected, PitStopSmartPreflightFillService.IsSmartPreflightTitle(title));
        }

        [Theory]
        [InlineData("文本", "S/N.:GCP10402BXII%Page Number;padding=4;offset=3682%V1")]
        [InlineData("文本：", "S/N.:GCP10402BXII%Page Number;padding=4;offset=3682%V1")]
        [InlineData("流水号", "S/N.:GCP10402BXII%Page Number;padding=4;offset=3682%V1")]
        [InlineData("页数", "45")]
        [InlineData("页数:", "45")]
        [InlineData("张数", "90")]
        [InlineData("字号", "5")]
        [InlineData("文本大小", "5")]
        [InlineData("文本大小：", "5")]
        [InlineData("成品宽度", "80 mm")]
        [InlineData("成品宽度:", "80 mm")]
        [InlineData("成品宽", "80 mm")]
        [InlineData("成品高度", "50.5 mm")]
        [InlineData("成品高", "50.5 mm")]
        [InlineData("尺寸", null)]
        [InlineData("字体", "ArialMT")]
        [InlineData("首码", "S/N.:GCP10402BXII3683V1")]
        [InlineData("尾码", "S/N.:GCP10402BXII3727V1")]
        [InlineData("偏移", "3682")]
        [InlineData("位数", "4")]
        [InlineData("未知自定义项", null)]
        public void MapsUnifiedVariableNamesToExtractedValues(string label, string expected)
        {
            var values = new PitStopSmartPreflightValues
            {
                TemplateText = "S/N.:GCP10402BXII%Page Number;padding=4;offset=3682%V1",
                FirstCode = "S/N.:GCP10402BXII3683V1",
                LastCode = "S/N.:GCP10402BXII3727V1",
                PageCount = 45,
                TotalPieces = 90,
                Width = 4,
                Offset = 3682,
                FontSizePt = "5",
                FontName = "ArialMT",
                FinishedWidthMm = "80",
                FinishedHeightMm = "50.5"
            };

            Assert.Equal(expected, PitStopSmartPreflightFillService.ResolveValueForVariable(label, values));
        }

        [Theory]
        [InlineData(false, "AA0051", false)]
        [InlineData(true, "S/N:", false)]
        [InlineData(true, "AA0052", false)]
        [InlineData(true, "AA0051", true)]
        public void OnlyAConfirmedProductSerialEndpointProvidesAutomaticFontValues(bool fromProduct,
            string matched, bool expected)
        {
            var style = new PitStopSerialStyleInfo
            {
                IsFromProductArea = fromProduct,
                MatchedText = matched,
                FontName = "Helvetica",
                FontSizePt = 17
            };
            Assert.Equal(expected, PitStopSerialPresenter.VerifiedProductSerialStyle(style, "AA0051", "AA0053") != null);
        }

        [Theory]
        [InlineData("5", "5", true, true)]
        [InlineData("5 pt", "5", true, true)]
        [InlineData("5mm", "5", true, true)]
        [InlineData("50 pt", "5", true, false)]
        [InlineData("50", "5", true, false)]
        [InlineData("5.5 pt", "5", true, false)]
        [InlineData("5 pt", "5", false, false)]
        public void SpinnerValueVerificationRejectsNumericPrefixMismatches(string observed, string expected,
            bool isSpinner, bool shouldMatch)
        {
            Assert.Equal(shouldMatch, PitStopSmartPreflightFillService.MatchesWrittenValue(observed, expected, isSpinner));
        }

        [Fact]
        public void RowInputMatchingPrefersVerticallyAlignedControlWhenUpperRowIsSkipped()
        {
            var inputs = new List<Rect>
            {
                // 上方一个较高的多行文本框（跳过未填），与下方行同左对齐
                new Rect(150, 10, 220, 60),
                // 当前行右侧精确对齐的输入框
                new Rect(150, 76, 220, 24)
            };
            var labelBounds = new Rect(20, 78, 100, 20);

            int matched = PitStopSmartPreflightFillService.FindBestInputIndex(labelBounds, inputs, new HashSet<int>());
            Assert.Equal(1, matched);
        }

        [Theory]
        [InlineData("80 mm", "80", "mm", true, true)]
        [InlineData("80.00 mm", "80", "mm", true, true)]
        [InlineData("80mm", "80", "mm", true, true)]
        [InlineData("80", "80", "mm", true, false)]
        [InlineData("80", "80", "mm", false, true)]
        [InlineData("80 mm", "80", "mm", false, true)]
        [InlineData("80 pt", "80", "mm", false, false)]
        [InlineData("800 mm", "80", "mm", true, false)]
        [InlineData("80.5 mm", "80", "mm", true, false)]
        [InlineData("5", "5", null, false, true)]
        [InlineData("5.00", "5", null, false, true)]
        [InlineData("5 pt", "5", null, false, true)]
        [InlineData("50", "5", null, false, false)]
        [InlineData("5.5", "5", null, false, false)]
        public void NumericValueVerificationHandlesUnitsAndFormatting(string observed, string expectedNumeric,
            string expectedUnit, bool requireUnit, bool shouldMatch)
        {
            Assert.Equal(shouldMatch,
                PitStopSmartPreflightFillService.MatchesWrittenNumericValue(observed, expectedNumeric, expectedUnit, requireUnit));
        }

        [Fact]
        public void BuildWriteCandidatesAdaptsToUnitSuffixAndExistingFieldFormat()
        {
            var lengthCandidates = PitStopSmartPreflightFillService.BuildWriteCandidates("0 mm", "80 mm", true, "80", "mm");
            Assert.Equal(2, lengthCandidates.Count);
            Assert.Equal(("80 mm", true), lengthCandidates[0]);
            Assert.Equal(("80", false), lengthCandidates[1]);

            var plainFontSize = PitStopSmartPreflightFillService.BuildWriteCandidates("0", "6.5", true, "6.5", null);
            Assert.Single(plainFontSize);
            Assert.Equal(("6.5", false), plainFontSize[0]);

            var ptFontSize = PitStopSmartPreflightFillService.BuildWriteCandidates("0 pt", "6.5", true, "6.5", null);
            Assert.Equal(2, ptFontSize.Count);
            Assert.Equal(("6.5 pt", false), ptFontSize[0]);
            Assert.Equal(("6.5", false), ptFontSize[1]);
        }

        [Fact]
        public void TryComputePtCompensatedInput_DetectsPtToMmConversionAndReturnsExactPoints()
        {
            // 复现用户实测截图：目标 65 mm / 40 mm 被 PitStop 按 pt 解析并显示为 22.9306 mm / 14.1111 mm
            string ptFor65 = PitStopSmartPreflightFillService.TryComputePtCompensatedInput("22.9306 mm", "65", "mm");
            string ptFor40 = PitStopSmartPreflightFillService.TryComputePtCompensatedInput("14.1111 mm", "40", "mm");

            Assert.NotNull(ptFor65);
            Assert.NotNull(ptFor40);
            Assert.InRange(double.Parse(ptFor65, System.Globalization.CultureInfo.InvariantCulture), 184.24, 184.26);
            Assert.InRange(double.Parse(ptFor40, System.Globalization.CultureInfo.InvariantCulture), 113.38, 113.40);

            // 已经精确显示 65 mm 时不触发二次换算
            Assert.Null(PitStopSmartPreflightFillService.TryComputePtCompensatedInput("65 mm", "65", "mm"));
            // 非 mm 长度变量不触发
            Assert.Null(PitStopSmartPreflightFillService.TryComputePtCompensatedInput("22.9306 pt", "65", null));
        }
    }
}
