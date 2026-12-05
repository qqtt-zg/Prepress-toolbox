using System.Drawing;
using System.Linq;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class PitStopSerialParserServiceTests
    {
        [Fact]
        public void Tail4ProducesTemplateAndPreview()
        {
            var result = PitStopSerialParserService.ParseSerial(
                "DA396UK02050127000001-DA396UK02050127000200");
            Assert.Equal("DA396UK02050127000001", result.FirstCode);
            Assert.Equal(200, result.Selected.Count);
            Assert.Equal(4, result.Selected.Width);
            Assert.Equal(0, result.Selected.GetOffset(1));
            Assert.Equal("DA396UK02050127000002", result.Selected.SecondCode);
            Assert.Equal("DA396UK0205012700%Page Number;padding=4;offset=0%", result.Selected.BuildTemplate("%Page Number%"));
        }

        [Theory]
        [InlineData("到")]
        [InlineData("-")]
        [InlineData("～")]
        public void HyphensInsideCodesAndCopiesArePreserved(string separator)
        {
            var result = PitStopSerialParserService.ParseSerial(
                $"222434-19117451-2611-00001{separator}222434-19117451-2611-00008\n一式两份", tailWidth: 5);
            Assert.Equal("222434-19117451-2611-00001", result.FirstCode);
            Assert.Equal("222434-19117451-2611-%Page Number;padding=5;offset=0%", result.Selected.BuildTemplate("%Page Number%"));
            Assert.Equal(8, result.Selected.Count);
            Assert.Equal(2, result.CopiesPerNumber);
            Assert.Equal(16, result.OutputPieces);
        }

        [Fact]
        public void MiddleVariableAutoSelectsOnlyWhenOrderQuantityUniquelyMatchesSequence()
        {
            const string text = "32B0010127到32B0500127";
            // 无文件名张数提示时，中间变动位不自动拍板
            Assert.Null(PitStopSerialParserService.ParseSerial(text).Selected);
            Assert.Null(PitStopSerialParserService.ParseSerial(text, smartDiff: true).Selected);

            // 有唯一命中的订单张数（50张）时，自动选中 001→050
            var result = PitStopSerialParserService.ParseSerial(text, smartDiff: true, orderQuantity: 50);
            Assert.NotNull(result.Selected);
            Assert.Contains(result.Candidates, item => item.Count == 491);
            Assert.All(result.Suggestions, item => Assert.Equal(50, item.Count));
            Assert.Equal(3, result.Selected.Width);
            Assert.Equal("32B%Page Number;padding=3;offset=0%0127", result.Selected.BuildTemplate("%Page Number%"));
            Assert.Equal("32B0020127", result.Selected.SecondCode);
            Assert.Equal("32B0500127", result.Selected.LastCode);

            // 真实车间样例：HYS000992 100张（默认非 SmartDiff 模式也能借助 100 张自动识别中间变量 001→100）
            var shop = PitStopSerialParserService.ParseSerial("122S0011226-122S1001226",
                tailWidth: 4, smartDiff: false, orderQuantity: 100);
            Assert.NotNull(shop.Selected);
            Assert.Equal("122S", shop.Selected.Prefix);
            Assert.Equal("1226", shop.Selected.Suffix);
            Assert.Equal(3, shop.Selected.Width);
            Assert.Equal(100, shop.Selected.Count);
            Assert.Equal("122S%Page Number;padding=3;offset=0%1226", shop.Selected.BuildTemplate("%Page Number%"));

            // 含年份数字前缀时，不误吞年份末位非零数字
            var withYear = PitStopSerialParserService.ParseSerial("20260011226-20261001226",
                tailWidth: 4, smartDiff: false, orderQuantity: 100);
            Assert.NotNull(withYear.Selected);
            Assert.Equal("2026", withYear.Selected.Prefix);
            Assert.Equal("1226", withYear.Selected.Suffix);
            Assert.Equal(3, withYear.Selected.Width);

            // 张数不匹配时不自动选中
            Assert.Null(PitStopSerialParserService.ParseSerial("122S0011226-122S1001226",
                tailWidth: 4, smartDiff: false, orderQuantity: 80).Selected);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void QuantityMismatchKeepsVerifiedFirstCodeButRequiresTemplateConfirmation(bool smartDiff)
        {
            const string text = "GWL2000A2BXII5283V1到GWL2000A2BXII5322V1\n一式两份";
            var mismatch = PitStopSerialParserService.ParseSerial(text, smartDiff: smartDiff, orderQuantity: 39);
            Assert.Null(mismatch.Selected);
            Assert.Equal("GWL2000A2BXII5283V1", mismatch.CopyableFirstCode);
            Assert.Contains("数量不一致", mismatch.Warning);
            Assert.NotEmpty(mismatch.Candidates);

            var matching = PitStopSerialParserService.ParseSerial(text, smartDiff: smartDiff, orderQuantity: 80);
            Assert.Equal(40, matching.Selected.Count);
            Assert.Equal(80, matching.OutputPieces);
        }

        [Theory]
        [InlineData("S/N.: GWL2000A")]
        [InlineData("S/N.: GWL2000A\n2BXII5283V1~GWL2000A2BXII5322V1")]
        public void UnconfirmedFragmentIsVisibleButCannotBeCopiedAsFirstCode(string text)
        {
            var parsed = PitStopSerialParserService.ParseSerial(text);
            Assert.NotNull(parsed.FirstCode);
            Assert.Null(parsed.CopyableFirstCode);
        }

        [Fact]
        public void ManuallyReviewedSingleOcrCodeCanBeCopied()
        {
            const string text = "S/N: ABC0051";
            Assert.Null(PitStopSerialParserService.ParseSerial(text, orderQuantity: 1).CopyableFirstCode);
            Assert.Equal("ABC0051",
                PitStopSerialParserService.ParseSerial(text, singleCodeReviewed: true).CopyableFirstCode);
        }

        [Theory]
        [InlineData("流水号：AA09999到AA10000")]
        [InlineData("流水号：AA0014到AA0001")]
        [InlineData("流水号：AA0001")]
        [InlineData("AA0001到AA0008\nBB0010到BB0020")]
        [InlineData("型号：AA1111-AA2222\nMODEL NO.: DA396-02\nPO NO.: 5199272-UK\n尺寸：60*35mm\n2026-12-03")]
        public void UnsafeOrUnrelatedRangesDoNotSelectCounter(string text)
        {
            Assert.Null(PitStopSerialParserService.ParseSerial(text).Selected);
        }

        [Fact]
        public void OffsetUsesFirstParticipatingPageValue()
        {
            var result = PitStopSerialParserService.ParseSerial("ABC0051至ABC0053");
            Assert.Equal(50, result.Selected.GetOffset(1));
            Assert.Equal(48, result.Selected.GetOffset(3));
            Assert.Equal("ABC%Page Number;padding=4;offset=50%", result.Selected.BuildTemplate("%Page Number%"));
            Assert.Equal("ABC%Page Number;padding=4;offset=48%",
                result.Selected.BuildTemplate("%Page Number;padding=6;offset=123%", 3));
            Assert.Equal("ABC%Page Number;padding=4;offset=-1%", result.Selected.BuildTemplate("%Page Number%", 52));
            Assert.Equal("ABC%pagenr%", result.Selected.BuildTemplate("%pagenr%", 3));
        }

        [Fact]
        public void EqualEndpointsWithExplicitTailWidthProduceOneNumber()
        {
            var range = PitStopSerialParserService.ParseSerial("AA0051至AA0051");
            Assert.Equal(1, range.Selected.Count);
            Assert.Null(range.Selected.SecondCode);
            Assert.Null(PitStopSerialParserService.ParseSerial("AA0051至AA0051", smartDiff: true).Selected);
        }

        [Theory]
        [InlineData("PO#5199272-UK", "PO NO.：５１９９２７２-uk", true, PitStopPoStatus.Consistent)]
        [InlineData("PO NO.: 5199271-UK", "PO号:5199272-UK", true, PitStopPoStatus.Mismatch)]
        [InlineData("", "PO NO.: 5199272-UK", true, PitStopPoStatus.SingleSideOnly)]
        [InlineData("", "", true, PitStopPoStatus.NotDetected)]
        [InlineData("", "", false, PitStopPoStatus.NeedsReview)]
        [InlineData("5199999-UK", "5199999-UK；字体为Arial 18pt", true, PitStopPoStatus.NotDetected)]
        [InlineData("PO NO.:\nMODEL NO.: DA396-02", "", true, PitStopPoStatus.NeedsReview)]
        [InlineData("XPO: 5199272-UK", "", true, PitStopPoStatus.NotDetected)]
        [InlineData("PO NO.: 123456789012345678901234567890", "", true, PitStopPoStatus.NeedsReview)]
        [InlineData("PO NO.: 111-A\nPO NO.: 222-A", "PO NO.: 222-A", true, PitStopPoStatus.NeedsReview)]
        [InlineData("PO NO.: 11 22-A", "PO NO.: 1122-A", true, PitStopPoStatus.Mismatch)]
        public void PoRequiresIndependentEvidence(string body, string instructions, bool regionsVerified,
            PitStopPoStatus expected)
        {
            Assert.Equal(expected,
                PitStopSerialParserService.ComparePo(body, instructions, regionsVerified).Status);
        }

        [Theory]
        [InlineData(true, true, true, true, true, true)]
        [InlineData(false, true, true, true, true, false)]
        [InlineData(true, false, true, true, true, false)]
        [InlineData(true, true, false, true, true, false)]
        [InlineData(true, true, true, false, true, false)]
        [InlineData(true, true, true, true, false, false)]
        public void AutoCopyRequiresOptInVerifiedSourcePageMappingActionAndSerial(bool enabled, bool sourceVerified,
            bool mappingConfirmed, bool actionVerified, bool serialConfirmed, bool expected)
        {
            Assert.Equal(expected, PitStopSerialParserService.CanAutoCopy(enabled, sourceVerified, mappingConfirmed,
                actionVerified, serialConfirmed));
        }

        [Fact]
        public void IgnoresElectricalRatingsAndParsesRepeatedInlineSerialPrefix()
        {
            const string nameplateText =
                "220-240 V~, 50-60 Hz, 3000 W\n" +
                "编辑内容：S/N.:GCP10402BXII3683V1-GCP10402BXII3727V1";
            var r1 = PitStopSerialParserService.ParseSerial(nameplateText, tailWidth: 4, smartDiff: true);
            Assert.Equal("GCP10402BXII3683V1", r1.FirstCode);
            Assert.Equal("GCP10402BXII3727V1", r1.LastCode);
            Assert.Contains(r1.Candidates, c => c.Width == 4 && c.Count == 45 && c.Prefix == "GCP10402BXII" && c.Suffix == "V1");

            const string repeatedPrefixText =
                "流水号由S/N:GNC10082BXII5328V1-S/N:GNC10082BXII5357V1";
            var r2 = PitStopSerialParserService.ParseSerial(repeatedPrefixText, tailWidth: 4, smartDiff: true);
            Assert.Equal("GNC10082BXII5328V1", r2.FirstCode);
            Assert.Equal("GNC10082BXII5357V1", r2.LastCode);
            Assert.Contains(r2.Candidates, c => c.Width == 4 && c.Count == 30 && c.Prefix == "GNC10082BXII" && c.Suffix == "V1");
        }

        [Theory]
        [InlineData("流水号由S/N:AA0001-S/N:AA0003；BB0010到BB0012")]
        [InlineData("流水号由S/N:AA0001-S/N:AA0003，BB0010-BB0012")]
        [InlineData("AA0001到AA0003；BB0010-BB0012")]
        public void MixedRangesOnOneLineStillRequireManualReview(string text)
        {
            var result = PitStopSerialParserService.ParseSerial(text, orderQuantity: 3);
            Assert.Null(result.Selected);
            Assert.Null(result.CopyableFirstCode);
            Assert.Contains("多个流水号范围", result.Warning);
        }

        [Theory]
        [InlineData("-", false)]
        [InlineData("-", true)]
        [InlineData("至", false)]
        [InlineData("~", true)]
        public void ParsesRangeWhenOnlyTheLastCodeHasTheSerialLabel(string separator, bool smartDiff)
        {
            string text = "S/N:GPG22012BXII3649V1\n" +
                $"流水号由GPG22012BXII3649V1{separator}S/N:GPG22012BXII3823V1\n一式一份";
            var result = PitStopSerialParserService.ParseSerial(text, smartDiff: smartDiff, orderQuantity: 175);

            Assert.Equal("S/N:", result.DetectedPrefix);
            Assert.Equal("GPG22012BXII3649V1", result.CopyableFirstCode);
            Assert.Equal("GPG22012BXII3823V1", result.LastCode);
            Assert.Equal(175, result.Selected.Count);
            Assert.Equal(4, result.Selected.Width);
            Assert.Equal("GPG22012BXII%Page Number;padding=4;offset=3648%V1",
                result.Selected.BuildTemplate("%Page Number%"));
        }

        [Theory]
        [InlineData("型号：GPG22012BXII3649V1-S/N:GPG22012BXII3823V1")]
        [InlineData("流水号由GPG22012BXII3649V1-S/N:GPG22012CXII3823V1")]
        [InlineData("AA0051-SERIALAA0053")]
        public void TailLabelDoesNotTurnUnrelatedTextIntoACopyableRange(string text)
        {
            var result = PitStopSerialParserService.ParseSerial(text);
            Assert.Null(result.CopyableFirstCode);
            Assert.Null(result.Selected);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FixedVersionSuffixSerialAutoSelectsFourDigitCounter(bool smartDiff)
        {
            const string text = "S/N:GDF10102BXII3243V1-GDF10102BXII3367V1";
            var result = PitStopSerialParserService.ParseSerial(text, tailWidth: 4, smartDiff: smartDiff,
                orderQuantity: smartDiff ? 125 : (int?)null);
            Assert.NotNull(result.Selected);
            Assert.Equal("GDF10102BXII", result.Selected.Prefix);
            Assert.Equal("V1", result.Selected.Suffix);
            Assert.Equal(4, result.Selected.Width);
            Assert.Equal(125, result.Selected.Count);
            Assert.Equal("GDF10102BXII%Page Number;padding=4;offset=3242%V1",
                result.Selected.BuildTemplate("%Page Number%"));
            Assert.Equal("S/N:", result.DetectedPrefix);
        }

        [Theory]
        [InlineData("S/N:AA0051", "S/N:")]
        [InlineData("Serial No.: AA0051", "Serial No.: ")]
        [InlineData("S/N:AA0052", null)]
        [InlineData("S/N:", null)]
        [InlineData("AA0051", null)]
        [InlineData("MODEL: S/N:AA0051", null)]
        public void DetectsPrefixFromTheProductFirstCodeOnly(string bodyText, string expected)
        {
            var lines = new[]
            {
                new PitStopPdfTextLine(bodyText, new RectangleF(0.1f, 0.25f, 0.3f, 0.03f)),
                new PitStopPdfTextLine("更改内容：PO: 123-UK", new RectangleF(0.1f, 0.5f, 0.3f, 0.02f)),
                new PitStopPdfTextLine("S/N.:AA0051-AA0053", new RectangleF(0.1f, 0.53f, 0.35f, 0.03f))
            };

            Assert.Equal(expected, PitStopSerialParserService.FindProductSerialPrefix(lines, "AA0051",
                RectangleF.Empty, RectangleF.Empty, new[] { "更改内容" }));
        }

        [Fact]
        public void HonorsExplicitSideBySideRegionsAndIgnoresAmbiguousProductPrefixes()
        {
            var left = new RectangleF(0f, 0.1f, 0.45f, 0.6f);
            var right = new RectangleF(0.5f, 0.1f, 0.45f, 0.6f);
            var product = new PitStopPdfTextLine("Serial No.: AA0051", new RectangleF(0.1f, 0.25f, 0.25f, 0.03f));
            var note = new PitStopPdfTextLine("S/N:AA0051", new RectangleF(0.6f, 0.25f, 0.25f, 0.03f));
            var conflictingProduct = new PitStopPdfTextLine("S/N:AA0051", new RectangleF(0.1f, 0.35f, 0.25f, 0.03f));

            Assert.Equal("Serial No.: ", PitStopSerialParserService.FindProductSerialPrefix(new[] { product, note },
                "AA0051", left, right, null));
            Assert.Null(PitStopSerialParserService.FindProductSerialPrefix(new[] { product, note, conflictingProduct },
                "AA0051", left, right, null));
            Assert.Null(PitStopSerialParserService.FindProductSerialPrefix(new[] { product },
                "AA0051", RectangleF.Empty, RectangleF.Empty, null));
        }

        [Theory]
        [InlineData("DA396UK02050127000001-DA396UK02050127000200", null)]
        [InlineData("流水号：AA0051至AA0053", null)]
        [InlineData("编辑内容：流水号 122S0011226-122S1001226", null)]
        [InlineData("流水号由S/N:GNC10082BXII5328V1-S/N:GNC10082BXII5357V1", "S/N:")]
        [InlineData("编辑内容：S/N.:GCP10402BXII3683V1-GCP10402BXII3727V1", "S/N.:")]
        [InlineData("Serial No.: DA3960001 至 DA3960040", "Serial No.: ")]
        [InlineData("流水号：S/N:AA0051至AA0053", "S/N:")]
        [InlineData("S/N：AA0051至AA0053", "S/N:")]
        public void DetectsOriginalLiteralSerialPrefixOnlyWhenPresent(string text, string expectedPrefix)
        {
            var result = PitStopSerialParserService.ParseSerial(text, tailWidth: 4, smartDiff: true);
            Assert.Equal(expectedPrefix, result.DetectedPrefix);
        }
    }
}
