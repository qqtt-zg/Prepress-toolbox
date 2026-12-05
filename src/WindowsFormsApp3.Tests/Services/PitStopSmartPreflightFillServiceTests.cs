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
                FontName = "ArialMT"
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
    }
}
