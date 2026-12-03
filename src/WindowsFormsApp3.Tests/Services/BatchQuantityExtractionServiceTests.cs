using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class BatchQuantityExtractionServiceTests
    {
        [Fact]
        public void ParseUnits_ShouldSplitByEnglishAndChineseCommas_TrimAndDeduplicate()
        {
            var units = BatchQuantityExtractionService.ParseUnits(" 张 , 个，pcs , PCS ,  ,份");

            Assert.Equal(new[] { "张", "个", "pcs", "份" }, units);
        }

        [Fact]
        public void NormalizeUnitsSetting_ShouldReturnCommaSeparatedUnits()
        {
            string normalized = BatchQuantityExtractionService.NormalizeUnitsSetting(" 张， 个 , pcs ");

            Assert.Equal("张,个,pcs", normalized);
        }

        [Fact]
        public void ResolveUnitsSettingOrDefault_ShouldFallbackToDefaultWhenEmpty()
        {
            Assert.Equal("张", BatchQuantityExtractionService.ResolveUnitsSettingOrDefault(" , ， "));
            Assert.Equal("张,pcs", BatchQuantityExtractionService.ResolveUnitsSettingOrDefault("张，pcs"));
        }

        [Theory]
        [InlineData("海报_500张.pdf", "张,个,pcs", "500")]
        [InlineData("标签_200 个.pdf", "张,个,pcs", "200")]
        [InlineData("box-1200PCS-v2.pdf", "张,个,pcs", "1200")]
        [InlineData("100pcs_test.pdf", "pc,pcs", "100")]
        public void ExtractSingleQuantity_ShouldReturnUniqueMatch_WhenExactlyOneMatchFound(
            string fileName,
            string rawUnits,
            string expectedQuantity)
        {
            var units = BatchQuantityExtractionService.ParseUnits(rawUnits);

            var result = BatchQuantityExtractionService.ExtractSingleQuantity(fileName, units);

            Assert.Equal(QuantityExtractionStatus.UniqueMatch, result.Status);
            Assert.Equal(expectedQuantity, result.Quantity);
            Assert.Single(result.MatchedValues);
            Assert.Single(result.MatchedTokens);
        }

        [Theory]
        [InlineData("A款100张_B款200张.pdf", "张,个,pcs", new[] { "100", "200" })]
        [InlineData("包装盒_100个_500张.pdf", "张,个,pcs", new[] { "100", "500" })]
        [InlineData("海报_100张_100个.pdf", "张,个", new[] { "100", "100" })]
        public void ExtractSingleQuantity_ShouldReturnMultipleMatches_WhenMoreThanOneQuantityFound(
            string fileName,
            string rawUnits,
            string[] expectedValues)
        {
            var units = BatchQuantityExtractionService.ParseUnits(rawUnits);

            var result = BatchQuantityExtractionService.ExtractSingleQuantity(fileName, units);

            Assert.Equal(QuantityExtractionStatus.MultipleMatches, result.Status);
            Assert.Null(result.Quantity);
            Assert.Equal(expectedValues, result.MatchedValues);
            Assert.Equal(expectedValues.Length, result.MatchedTokens.Count);
        }

        [Fact]
        public void ExtractSingleQuantity_ShouldReturnNoMatch_WhenNoUnitMatched()
        {
            var units = BatchQuantityExtractionService.ParseUnits("张,个,pcs");

            var result = BatchQuantityExtractionService.ExtractSingleQuantity("海报_2026版.pdf", units);

            Assert.Equal(QuantityExtractionStatus.NoMatch, result.Status);
            Assert.Null(result.Quantity);
            Assert.Empty(result.MatchedValues);
        }

        [Fact]
        public void AppSettings_BatchExtractQuantityUnits_ShouldPersistAcrossReload()
        {
            string original = AppSettings.BatchExtractQuantityUnits;
            try
            {
                AppSettings.BatchExtractQuantityUnits = "张，个,pcs";
                AppSettings.Save();

                AppSettings.Reload();

                Assert.Equal("张,个,pcs", AppSettings.BatchExtractQuantityUnits);
            }
            finally
            {
                AppSettings.BatchExtractQuantityUnits = original;
                AppSettings.Save();
            }
        }

        [Theory]
        [InlineData("4×5 · 20版", 20)]
        [InlineData("3×6 · 18版", 18)]
        [InlineData("20", 20)]
        [InlineData("4×5", 20)]
        [InlineData("4x5", 20)]
        public void TryParseLayoutCount_ShouldParseValidLayoutStrings(string layoutInfo, int expected)
        {
            bool ok = BatchQuantityExtractionService.TryParseLayoutCount(layoutInfo, out int actual);

            Assert.True(ok);
            Assert.Equal(expected, actual);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("-")]
        [InlineData("0")]
        [InlineData("无")]
        public void TryParseLayoutCount_ShouldReturnFalse_WhenLayoutInvalid(string layoutInfo)
        {
            bool ok = BatchQuantityExtractionService.TryParseLayoutCount(layoutInfo, out int actual);

            Assert.False(ok);
            Assert.Equal(0, actual);
        }

        [Theory]
        [InlineData("100", "4×5 · 20版", 2, 140, 40)]
        [InlineData("100", "4×5 · 20版", -2, 60, -40)]
        [InlineData("10", "4×5 · 20版", -2, 1, -40)]
        [InlineData("", "3×4 · 12版", 3, 36, 36)]
        public void TryAdjustQuantityByPlates_ShouldComputeExpectedQuantity(
            string currentQty,
            string layoutInfo,
            int plateDelta,
            int expectedNewQty,
            int expectedItemDelta)
        {
            bool ok = BatchQuantityExtractionService.TryAdjustQuantityByPlates(
                currentQty,
                layoutInfo,
                plateDelta,
                out int actualNewQty,
                out int actualItemDelta);

            Assert.True(ok);
            Assert.Equal(expectedNewQty, actualNewQty);
            Assert.Equal(expectedItemDelta, actualItemDelta);
        }

        [Fact]
        public void TryAdjustQuantityByPlates_ShouldReturnFalse_WhenLayoutMissing()
        {
            bool ok = BatchQuantityExtractionService.TryAdjustQuantityByPlates("100", "-", 2, out _, out _);

            Assert.False(ok);
        }

        [Theory]
        [InlineData(50, false, false, 0, true, 50)]
        [InlineData(2, true, true, 20, true, 40)]
        [InlineData(0, true, false, 0, true, 0)]
        [InlineData(2, true, false, 20, false, 0)]
        [InlineData(2, true, true, 0, false, 0)]
        public void TryResolveSingleFileIncrementDelta_ShouldComputeExpectedDelta(
            int inputIncrement,
            bool byPlates,
            bool isImpositionEnabled,
            int layoutCount,
            bool expectedSuccess,
            int expectedDelta)
        {
            bool ok = BatchQuantityExtractionService.TryResolveSingleFileIncrementDelta(
                inputIncrement,
                byPlates,
                isImpositionEnabled,
                layoutCount,
                out int actualDelta);

            Assert.Equal(expectedSuccess, ok);
            Assert.Equal(expectedDelta, actualDelta);
        }

        [Fact]
        public void BuildSingleFileIncrementToolTip_ShouldIncludePlateFormulaAndFinalPreview()
        {
            string tip = BatchQuantityExtractionService.BuildSingleFileIncrementToolTip(
                "100,200",
                "2",
                byPlates: true,
                isImpositionEnabled: true,
                layoutCount: 20);

            Assert.Contains("+2版 × 20 = +40个", tip);
            Assert.Contains("最终：140,240", tip);
        }

        [Fact]
        public void BuildSingleFileIncrementToolTip_ShouldWarnWhenPlateModeWithoutImposition()
        {
            string tip = BatchQuantityExtractionService.BuildSingleFileIncrementToolTip(
                "500",
                "2",
                byPlates: true,
                isImpositionEnabled: false,
                layoutCount: 20);

            Assert.Contains("未启用拼版", tip);
        }

        [Fact]
        public void AppSettings_BatchAdjustQuantitySettings_ShouldPersistAcrossReload()
        {
            bool origMode = AppSettings.BatchAdjustQuantityByPlates;
            int origPiece = AppSettings.BatchAdjustQuantityPieceDelta;
            int origPlate = AppSettings.BatchAdjustQuantityPlateDelta;
            try
            {
                AppSettings.BatchAdjustQuantityByPlates = true;
                AppSettings.BatchAdjustQuantityPieceDelta = 50;
                AppSettings.BatchAdjustQuantityPlateDelta = 3;
                AppSettings.Save();

                AppSettings.Reload();

                Assert.True(AppSettings.BatchAdjustQuantityByPlates);
                Assert.Equal(50, AppSettings.BatchAdjustQuantityPieceDelta);
                Assert.Equal(3, AppSettings.BatchAdjustQuantityPlateDelta);
            }
            finally
            {
                AppSettings.BatchAdjustQuantityByPlates = origMode;
                AppSettings.BatchAdjustQuantityPieceDelta = origPiece;
                AppSettings.BatchAdjustQuantityPlateDelta = origPlate;
                AppSettings.Save();
            }
        }
    }
}
