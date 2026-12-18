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

        [Fact]
        public void ExcludesTemperatureRangesWithCelsiusSymbolAndSupportsSnAndInlinePoSerial()
        {
            string text = "温度范围：100-120 ℃\n温度：200-220°C\nPO NO.: 5199272-UK  S/N: AA0001-AA0050";
            var result = PitStopSerialParserService.ParseSerial(text, tailWidth: 4, smartDiff: true);
            Assert.NotNull(result.Selected);
            Assert.Equal("AA0001", result.FirstCode);
            Assert.Equal("AA0050", result.LastCode);
            Assert.Equal("S/N: ", result.DetectedPrefix);

            var snLabeled = PitStopSerialParserService.ParseSerial("SN: BB0011-BB0020", tailWidth: 4, smartDiff: true);
            Assert.NotNull(snLabeled.Selected);
            Assert.Equal("BB0011", snLabeled.FirstCode);
            Assert.Equal("BB0020", snLabeled.LastCode);
            Assert.Equal("SN: ", snLabeled.DetectedPrefix);

            // 确保 SN0001-SN0050 这类以 SN 作为编码本身前缀的号码不会被误剥离
            var snAsCode = PitStopSerialParserService.ParseSerial("SN0001-SN0050", tailWidth: 4, smartDiff: true);
            Assert.NotNull(snAsCode.Selected);
            Assert.Equal("SN0001", snAsCode.FirstCode);
            Assert.Null(snAsCode.DetectedPrefix);
        }

        [Fact]
        public void FindsCorrectSpanFontForSerialWithAlphanumericSuffixAcrossSpans()
        {
            var spans = new[]
            {
                new PitStopPdfTextSpan("Model 2025 ", new RectangleF(0.1f, 0.2f, 0.2f, 0.03f), "Impact", 12f),
                new PitStopPdfTextSpan("S/N:GCP1040", new RectangleF(0.3f, 0.2f, 0.2f, 0.03f), "ArialMT", 6f),
                new PitStopPdfTextSpan("3683V1", new RectangleF(0.5f, 0.2f, 0.15f, 0.03f), "ArialMT", 6f)
            };
            var lines = new[]
            {
                new PitStopPdfTextLine("Model 2025 S/N:GCP10403683V1", new RectangleF(0.1f, 0.2f, 0.55f, 0.03f), spans),
                new PitStopPdfTextLine("更改内容：GCP10403683V1-GCP10403727V1", new RectangleF(0.1f, 0.6f, 0.6f, 0.03f))
            };
            var serial = PitStopSerialParserService.ParseSerial("更改内容：GCP10403683V1-GCP10403727V1", 4, true);

            var style = PitStopSerialParserService.FindProductSerialStyle(lines, serial,
                RectangleF.Empty, RectangleF.Empty, new[] { "更改内容" });

            Assert.NotNull(style);
            Assert.Equal("ArialMT", style.FontName);
            Assert.Equal(6f, style.FontSizePt);
        }

        [Theory]
        [InlineData("P.O.: 5199272-UK", "PO NO.: 5199272-UK，流水号：AA0001-AA0050", PitStopPoStatus.Consistent, true)]
        [InlineData("PO NO.: 5199272-UK  S/N: AA0001", "PO号:5199272-UK；字体为Arial 18pt", PitStopPoStatus.Consistent, true)]
        [InlineData("PO: 5199271-UK", "PO: 5199272-UK (新单)", PitStopPoStatus.Mismatch, true)]
        [InlineData("POWER: 3000W\nPORT: 8080\nPOST: 12345", "更改内容：S/N: AA0001-AA0050", PitStopPoStatus.NotDetected, false)]
        [InlineData("PO: NONE", "PO: N/A", PitStopPoStatus.NeedsReview, true)]
        public void PoExtractionHandlesInlinePunctuationDotPrefixAndRejectsFalsePositives(
            string body, string instructions, PitStopPoStatus expectedStatus, bool expectedHasPo)
        {
            var result = PitStopSerialParserService.ComparePo(body, instructions, regionsVerified: true);
            Assert.Equal(expectedStatus, result.Status);
            Assert.Equal(expectedHasPo, result.HasDetectedPo);
        }

        [Fact]
        public void AnalyzePoHidesWhenAbsentAndAutoComparesWhenSplitAnchorsExist()
        {
            var anchors = new[] { "更改内容", "修改内容", "编辑内容" };

            // 1. 全页无 PO（含干扰词 POWER/PORT）-> HasDetectedPo=false，界面应隐藏 PO 区
            var noPoLines = new[]
            {
                new PitStopPdfTextLine("POWER: 220-240V 3000W", new RectangleF(0.1f, 0.2f, 0.4f, 0.03f)),
                new PitStopPdfTextLine("更改内容：S/N: AA0001-AA0050", new RectangleF(0.1f, 0.6f, 0.5f, 0.03f))
            };
            var noPo = PitStopSerialParserService.AnalyzePo(noPoLines, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.False(noPo.HasDetectedPo);
            Assert.Equal(PitStopPoStatus.NotDetected, noPo.Status);

            // 2. 自动分界：正文与更改说明 PO 一致 -> 无需手动框选直接判一致
            var matchLines = new[]
            {
                new PitStopPdfTextLine("PO NO.: 5199272-UK", new RectangleF(0.1f, 0.2f, 0.4f, 0.03f)),
                new PitStopPdfTextLine("更改内容：PO号: 5199272-UK，流水号 AA0001-AA0050", new RectangleF(0.1f, 0.6f, 0.6f, 0.03f))
            };
            var matched = PitStopSerialParserService.AnalyzePo(matchLines, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(matched.HasDetectedPo);
            Assert.True(matched.IsAutoSplit);
            Assert.Equal(PitStopPoStatus.Consistent, matched.Status);

            // 3. 自动分界：正文与说明 PO 冲突 -> 直接红灯告警
            var mismatchLines = new[]
            {
                new PitStopPdfTextLine("PO NO.: 5199271-UK", new RectangleF(0.1f, 0.2f, 0.4f, 0.03f)),
                new PitStopPdfTextLine("更改内容：PO: 5199272-UK", new RectangleF(0.1f, 0.6f, 0.5f, 0.03f))
            };
            var mismatched = PitStopSerialParserService.AnalyzePo(mismatchLines, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(mismatched.HasDetectedPo);
            Assert.Equal(PitStopPoStatus.Mismatch, mismatched.Status);

            // 4. 自动分界：仅说明区读到 PO（例如正文 PO 已转曲）-> 提示单侧 PO
            var singleLines = new[]
            {
                new PitStopPdfTextLine("MODEL: MGB-578", new RectangleF(0.1f, 0.2f, 0.4f, 0.03f)),
                new PitStopPdfTextLine("更改内容：PO: 5199272-UK", new RectangleF(0.1f, 0.6f, 0.5f, 0.03f))
            };
            var single = PitStopSerialParserService.AnalyzePo(singleLines, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(single.HasDetectedPo);
            Assert.Equal(PitStopPoStatus.SingleSideOnly, single.Status);

            // 5. 无明确分界线但存在 PO -> 绝不隐藏，保留 HasDetectedPo=true 提醒框选
            var noAnchorLines = new[]
            {
                new PitStopPdfTextLine("PO NO.: 5199272-UK", new RectangleF(0.1f, 0.2f, 0.4f, 0.03f)),
                new PitStopPdfTextLine("S/N: AA0001-AA0050", new RectangleF(0.1f, 0.4f, 0.4f, 0.03f))
            };
            var needsReview = PitStopSerialParserService.AnalyzePo(noAnchorLines, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(needsReview.HasDetectedPo);
            Assert.Equal(PitStopPoStatus.NeedsReview, needsReview.Status);
        }

        [Fact]
        public void BuildReleaseBasesAndWithCountSupportQuantityMismatchInvertedAndSingleCode()
        {
            // 1. 截图同款：原稿 4863→5082 (220号) 与文件名 300张 不一致，按首码放行 300 个
            var mismatch = PitStopSerialParserService.ParseSerial(
                "S/N: GCMS10012BXII4863V1-GCMS10012BXII5082V1", 4, smartDiff: true, orderQuantity: 300);
            Assert.Null(mismatch.Selected);
            var bases = PitStopSerialParserService.BuildReleaseBases(mismatch, 4);
            Assert.NotEmpty(bases);
            var released = bases[0].WithCount(300);
            Assert.Equal("GCMS10012BXII4863V1", released.FirstCode);
            Assert.Equal("GCMS10012BXII5162V1", released.LastCode);
            Assert.Equal(300, released.Count);
            Assert.Equal("GCMS10012BXII%Page Number;padding=4;offset=4862%V1",
                released.BuildTemplate("%Page Number%", 1));

            // 2. 倒序尾码：仍可基于首码 5082 与 V1 后缀提取放行基线
            var inverted = PitStopSerialParserService.ParseSerial(
                "S/N: GCMS10012BXII5082V1-GCMS10012BXII4863V1", 4, smartDiff: true);
            Assert.Null(inverted.Selected);
            var invertedBases = PitStopSerialParserService.BuildReleaseBases(inverted, 4);
            Assert.NotEmpty(invertedBases);
            Assert.Equal("GCMS10012BXII5082V1", invertedBases[0].FirstCode);
            Assert.Equal("V1", invertedBases[0].Suffix);
            Assert.Equal("GCMS10012BXII5181V1", invertedBases[0].WithCount(100).LastCode);

            // 3. 孤立首码带 V1 后缀：优先命中 4863（不误抓 V1 中的 1）
            var single = PitStopSerialParserService.ParseSerial(
                "S/N: GCMS10012BXII4863V1", 4, smartDiff: true, singleCodeReviewed: true);
            Assert.Null(single.Selected);
            var singleBases = PitStopSerialParserService.BuildReleaseBases(single, 4);
            Assert.NotEmpty(singleBases);
            Assert.Equal(4863, singleBases[0].Start);
            Assert.Equal("V1", singleBases[0].Suffix);
            Assert.Equal("GCMS10012BXII5162V1", singleBases[0].WithCount(300).LastCode);

            // 4. 歧义号段 BB0010-BB0020：返回两个可选变化位
            var ambiguous = PitStopSerialParserService.ParseSerial("SN: BB0010-BB0020", 4, smartDiff: true);
            Assert.Null(ambiguous.Selected);
            var ambBases = PitStopSerialParserService.BuildReleaseBases(ambiguous, 4);
            Assert.Contains(ambBases, b => b.Suffix == "" && b.Start == 10);
            Assert.Contains(ambBases, b => b.Suffix == "0" && b.Start == 1);
        }

        [Fact]
        public void ParsesUnpaddedCartonRangeAndFormatsPageCountTemplate()
        {
            string metroCartonText = string.Join("\n", new[]
            {
                "METRO / makro",
                "Art. No.: 4337231789463",
                "Schlüterstraße 5, 40235 Düsseldorf / 2665-601",
                "Carton Size: 51*43*25 cm",
                "Origin   Qty   Carton No.",
                "China    1     1-100",
                "更改内容：",
                "Production Date：13.12.2026",
                "Carton No.：1-100到100-100",
                "Lot No.：2BXII",
                "一式一份，白色贴纸",
                "尺寸：74*105MM"
            });

            foreach (bool smartDiff in new[] { false, true })
            {
                var parsed = PitStopSerialParserService.ParseSerial(metroCartonText, tailWidth: 4,
                    smartDiff: smartDiff, orderQuantity: 100);
                Assert.NotNull(parsed.Selected);
                Assert.Equal("1-100", parsed.FirstCode);
                Assert.Equal("100-100", parsed.LastCode);
                Assert.Equal("1-100", parsed.CopyableFirstCode);
                Assert.True(string.IsNullOrEmpty(parsed.DetectedPrefix));
                Assert.True(parsed.Selected.IsUnpadded);
                Assert.Equal(100, parsed.Selected.Count);
                Assert.Equal("1-100", parsed.Selected.FirstCode);
                Assert.Equal("2-100", parsed.Selected.SecondCode);
                Assert.Equal("100-100", parsed.Selected.LastCode);
                Assert.Equal("%Page Number%-%Page Count%",
                    parsed.Selected.BuildTemplate("%Page Number;padding=4;offset=12%", firstPageValue: 1, allowPageCountToken: true));
                Assert.Equal("%Page Number%-100",
                    parsed.Selected.BuildTemplate("%Page Number%", firstPageValue: 1, allowPageCountToken: false));
            }

            // 斜杠写法（1/50至50/50）同样输出 %Page Number%/%Page Count%
            var slash = PitStopSerialParserService.ParseSerial("CTN No.: 1/50至50/50", 4, smartDiff: false, orderQuantity: 50);
            Assert.NotNull(slash.Selected);
            Assert.True(slash.Selected.IsUnpadded);
            Assert.Equal("%Page Number%/%Page Count%", slash.Selected.BuildTemplate("%Page Number%", 1, allowPageCountToken: true));

            // 非 1 起步（51-100到100-100）：分母 100 ≠ 页数 50，保留固定后缀 -100 并带 offset=50
            var offsetRange = PitStopSerialParserService.ParseSerial("Carton No.: 51-100到100-100", 4, smartDiff: false, orderQuantity: 50);
            Assert.NotNull(offsetRange.Selected);
            Assert.Equal("%Page Number;padding=1;offset=50%-100", offsetRange.Selected.BuildTemplate("%Page Number%", 1, allowPageCountToken: true));

            // 等长不补零箱号（如 1-2到2-2、1-9到9-9、10-50到20-50）：无需文件名张数即可直接自动锁定，不误提示“请确认实际变化位”
            var twoCartons = PitStopSerialParserService.ParseSerial(
                "更改内容：\nCarton No.：1-2到2-2\n一式两份，白色贴纸\n尺寸：105*148MM",
                tailWidth: 4, smartDiff: false, orderQuantity: null);
            Assert.NotNull(twoCartons.Selected);
            Assert.True(twoCartons.Selected.IsUnpadded);
            Assert.Null(twoCartons.Warning);
            Assert.Equal(2, twoCartons.CopiesPerNumber);
            Assert.Equal(2, twoCartons.Selected.Count);
            Assert.Equal(4, twoCartons.OutputPieces);
            Assert.Equal("%Page Number%-2",
                twoCartons.Selected.BuildTemplate("%Page Number%", firstPageValue: 1, allowPageCountToken: false));

            var nineCartons = PitStopSerialParserService.ParseSerial("Carton No.：1-9到9-9", 4, smartDiff: false);
            Assert.NotNull(nineCartons.Selected);
            Assert.Equal("%Page Number%-%Page Count%", nineCartons.Selected.BuildTemplate("%Page Number%", 1, allowPageCountToken: true));

            var midCartons = PitStopSerialParserService.ParseSerial("Carton No.：10-50到20-50", 4, smartDiff: false);
            Assert.NotNull(midCartons.Selected);
            Assert.Equal("%Page Number;padding=1;offset=9%-50", midCartons.Selected.BuildTemplate("%Page Number%", 1, allowPageCountToken: true));

            // 明确带前导零的 001-02到002-02（tailWidth=3）应保留补零位数，不当成不补零
            var paddedCartons = PitStopSerialParserService.ParseSerial("Carton No.：001-02到002-02", tailWidth: 3, smartDiff: false);
            Assert.NotNull(paddedCartons.Selected);
            Assert.False(paddedCartons.Selected.IsUnpadded);
            Assert.Equal(3, paddedCartons.Selected.Width);
        }

        [Fact]
        public void DetectsLeftProductRightInstructionSplitAndExtractsStyle()
        {
            string[] anchors = { "更改内容", "修改内容", "铭牌尺寸", "贴纸尺寸", "条码尺寸", "流水号编辑", "流水号由", "编辑内容" };
            var lines = new[]
            {
                new PitStopPdfTextLine("METRO PROFESSIONAL", new RectangleF(0.06f, 0.22f, 0.24f, 0.03f),
                    new[] { new PitStopPdfTextSpan("METRO PROFESSIONAL", new RectangleF(0.06f, 0.22f, 0.24f, 0.03f), "Helvetica-Bold", 10f) }),
                new PitStopPdfTextLine("Carton No.", new RectangleF(0.20f, 0.66f, 0.10f, 0.02f),
                    new[] { new PitStopPdfTextSpan("Carton No.", new RectangleF(0.20f, 0.66f, 0.10f, 0.02f), "Helvetica", 6f) }),
                new PitStopPdfTextLine("China 1 1-100", new RectangleF(0.06f, 0.71f, 0.24f, 0.03f),
                    new[]
                    {
                        new PitStopPdfTextSpan("China ", new RectangleF(0.06f, 0.71f, 0.08f, 0.03f), "Helvetica", 8f),
                        new PitStopPdfTextSpan("1 ", new RectangleF(0.15f, 0.71f, 0.04f, 0.03f), "Helvetica", 8f),
                        new PitStopPdfTextSpan("1-100", new RectangleF(0.21f, 0.71f, 0.09f, 0.03f), "Helvetica-Bold", 9f)
                    }),
                new PitStopPdfTextLine("更改内容：", new RectangleF(0.40f, 0.38f, 0.12f, 0.03f),
                    new[] { new PitStopPdfTextSpan("更改内容：", new RectangleF(0.40f, 0.38f, 0.12f, 0.03f), "SimHei", 12f) }),
                new PitStopPdfTextLine("Carton No.：1-100到100-100", new RectangleF(0.40f, 0.48f, 0.30f, 0.03f),
                    new[] { new PitStopPdfTextSpan("Carton No.：1-100到100-100", new RectangleF(0.40f, 0.48f, 0.30f, 0.03f), "SimHei", 12f) })
            };

            var split = PitStopSerialParserService.ResolveProductRegionSplit(
                lines.Select(l => (l.Text, l.Bounds)).ToList(), anchors);
            Assert.Equal(PitStopSerialParserService.ProductSplitMode.LeftProductRightInstruction, split.Mode);

            var serial = PitStopSerialParserService.ParseSerial("Carton No.：1-100到100-100", 4, smartDiff: false, orderQuantity: 100);
            var style = PitStopSerialParserService.FindProductSerialStyle(lines, serial, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.NotNull(style);
            Assert.True(style.IsFromProductArea);
            Assert.False(style.IsOutlinedOrMissing);
            Assert.Equal("1-100", style.MatchedText);
            Assert.Equal("Helvetica-Bold", style.FontName);
            Assert.Equal(9f, style.FontSizePt);
        }

        [Fact]
        public void AnalyzeBodyFirstCode_DetectsZeroPaddingMismatchAndBuildsBodyCounter()
        {
            string[] anchors = { "更改内容", "修改内容", "铭牌尺寸", "贴纸尺寸", "条码尺寸", "流水号编辑", "流水号由", "编辑内容" };
            var lines = new[]
            {
                new PitStopPdfTextLine("10.2026", new RectangleF(0.45f, 0.31f, 0.08f, 0.02f),
                    new[] { new PitStopPdfTextSpan("10.2026", new RectangleF(0.45f, 0.31f, 0.08f, 0.02f), "Arial-Black", 6.2f) }),
                new PitStopPdfTextLine("V2026100001", new RectangleF(0.45f, 0.34f, 0.12f, 0.02f),
                    new[] { new PitStopPdfTextSpan("V2026100001", new RectangleF(0.45f, 0.34f, 0.12f, 0.02f), "Arial-Black", 6.2f) }),
                new PitStopPdfTextLine("编辑内容：V20261000001-V20261000045", new RectangleF(0.19f, 0.56f, 0.57f, 0.04f),
                    new[] { new PitStopPdfTextSpan("编辑内容：V20261000001-V20261000045", new RectangleF(0.19f, 0.56f, 0.57f, 0.04f), "SimHei", 16f) }),
                new PitStopPdfTextLine("一式一份，尺寸：84*50MM，亚银过塑", new RectangleF(0.19f, 0.62f, 0.55f, 0.04f),
                    new[] { new PitStopPdfTextSpan("一式一份，尺寸：84*50MM，亚银过塑", new RectangleF(0.19f, 0.62f, 0.55f, 0.04f), "SimHei", 16f) })
            };

            var serial = PitStopSerialParserService.ParseSerial(
                string.Join("\n", lines.Select(l => l.Text)), 4, smartDiff: false, orderQuantity: null);
            Assert.NotNull(serial.Selected);
            Assert.Equal("V20261000001", serial.Selected.FirstCode);
            Assert.Equal(45, serial.Selected.Count);

            var check = PitStopSerialParserService.AnalyzeBodyFirstCode(lines, serial, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.Equal(PitStopBodySerialStatus.Mismatch, check.Status);
            Assert.True(check.HasMismatch);
            Assert.Equal("V2026100001", check.BodyCode);
            Assert.Equal("V20261000001", check.InstructionCode);
            string warning = check.BuildWarningMessage();
            Assert.Contains("流水号歧义", warning);
            Assert.Contains("11位", warning);
            Assert.Contains("12位", warning);

            var bodyCounter = PitStopSerialParserService.BuildCounterFromBodyCode(check.BodyCode, serial.Selected, 4);
            Assert.NotNull(bodyCounter);
            Assert.Equal("V2026100001", bodyCounter.FirstCode);
            Assert.Equal("V2026100045", bodyCounter.LastCode);
            Assert.Equal(45, bodyCounter.Count);
            Assert.Equal("V202610%Page Number;padding=4;offset=0%",
                bodyCounter.BuildTemplate("%Page Number%", firstPageValue: 1));
        }

        [Fact]
        public void AnalyzeBodyFirstCode_ConsistentOnExactMatchAndNoFalsePositiveOnModelOrOutlined()
        {
            string[] anchors = { "更改内容", "修改内容", "铭牌尺寸", "贴纸尺寸", "条码尺寸", "流水号编辑", "流水号由", "编辑内容" };

            // 1. 完全一致时不报歧义
            var exactLines = new[]
            {
                new PitStopPdfTextLine("V20261000001", new RectangleF(0.45f, 0.34f, 0.12f, 0.02f), new PitStopPdfTextSpan[0]),
                new PitStopPdfTextLine("编辑内容：V20261000001-V20261000045", new RectangleF(0.19f, 0.56f, 0.57f, 0.04f), new PitStopPdfTextSpan[0])
            };
            var serial = PitStopSerialParserService.ParseSerial("编辑内容：V20261000001-V20261000045", 4);
            var exactCheck = PitStopSerialParserService.AnalyzeBodyFirstCode(exactLines, serial, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.Equal(PitStopBodySerialStatus.Consistent, exactCheck.Status);
            Assert.False(exactCheck.HasMismatch);

            // 2. 正文流水号已转曲、仅剩型号/电气参数/日期时不误报歧义
            var outlinedLines = new[]
            {
                new PitStopPdfTextLine("KS-20", new RectangleF(0.45f, 0.22f, 0.08f, 0.02f), new PitStopPdfTextSpan[0]),
                new PitStopPdfTextLine("220 V", new RectangleF(0.45f, 0.28f, 0.08f, 0.02f), new PitStopPdfTextSpan[0]),
                new PitStopPdfTextLine("10.2026", new RectangleF(0.45f, 0.31f, 0.08f, 0.02f), new PitStopPdfTextSpan[0]),
                new PitStopPdfTextLine("编辑内容：V20261000001-V20261000045", new RectangleF(0.19f, 0.56f, 0.57f, 0.04f), new PitStopPdfTextSpan[0])
            };
            var outlinedCheck = PitStopSerialParserService.AnalyzeBodyFirstCode(outlinedLines, serial, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.Equal(PitStopBodySerialStatus.NotFound, outlinedCheck.Status);
            Assert.False(outlinedCheck.HasMismatch);
        }

        [Fact]
        public void ParseSerial_IgnoresTemperatureDecimalAndExplicitPhysicalUnitRanges()
        {
            // 复现真实稿件：慢煮机铭牌包含 "Temp. Range: 00.0~95.0℃ SN: VA58SVGVA2427010001" 与下方说明范围
            string nameplateText = string.Join("\n", new[]
            {
                "Sous vide",
                "Model: SVGVA24 Power: 0.7KW",
                "Volts: 220-240V Capacity: 24L",
                "Current: 3A Hertz: 50Hz",
                "Temp. Range: 00.0~95.0℃ SN: VA58SVGVA2427010001",
                "尺寸：80*50MM",
                "亚银过塑，一式一份",
                "更改内容：SN:VA58SVGVA2427010001 到SN:VA58SVGVA2427010036"
            });

            var result = PitStopSerialParserService.ParseSerial(nameplateText, 4, smartDiff: false, orderQuantity: 36);
            Assert.Null(result.Warning);
            Assert.NotNull(result.Selected);
            Assert.Equal("VA58SVGVA2427010001", result.Selected.FirstCode);
            Assert.Equal("VA58SVGVA2427010036", result.Selected.LastCode);
            Assert.Equal(36, result.Selected.Count);

            // 即使没有 "Temp. Range:" 前缀，单独一行的小数范围与带物理单位的波浪号/至范围也绝不能误判为流水号范围
            string standaloneMeasurements = string.Join("\n", new[]
            {
                "00.0~95.0℃",
                "0~95℃",
                "10~50 °C",
                "220~240V",
                "0.5-1.5A",
                "0.5~2.5",
                "更改内容：SN:VA58SVGVA2427010001 到SN:VA58SVGVA2427010036"
            });

            var standaloneResult = PitStopSerialParserService.ParseSerial(standaloneMeasurements, 4, smartDiff: false, orderQuantity: 36);
            Assert.Null(standaloneResult.Warning);
            Assert.NotNull(standaloneResult.Selected);
            Assert.Equal("VA58SVGVA2427010001", standaloneResult.Selected.FirstCode);
            Assert.Equal("VA58SVGVA2427010036", standaloneResult.Selected.LastCode);
            Assert.Equal(36, standaloneResult.Selected.Count);
        }

        [Fact]
        public void DotSeparatedSnPrefixIsRecognizedAsSerialRangeNotInterference()
        {
            string text = string.Join("\n", new[]
            {
                "25391270462100001",
                "亚银过塑，底色保留，尺寸：45*45MM，一式两份",
                "更改内容：",
                "S.N:25391270462100001-25391270462100050"
            });

            var result = PitStopSerialParserService.ParseSerial(text, tailWidth: 4, smartDiff: false, orderQuantity: 100);
            Assert.Null(result.Warning);
            Assert.NotNull(result.Selected);
            Assert.Equal("25391270462100001", result.Selected.FirstCode);
            Assert.Equal("25391270462100050", result.Selected.LastCode);
            Assert.Equal(50, result.Selected.Count);
            Assert.Equal(2, result.CopiesPerNumber);
            Assert.Equal(100, result.OutputPieces);
            Assert.Equal("S.N:", result.DetectedPrefix);
        }

        [Fact]
        public void CrossChecksCustOrderNoProductionDateAndLotNoAcrossTableBodyAndInstructions()
        {
            string[] anchors = { "更改内容", "修改内容", "编辑内容" };

            PitStopPdfTextLine[] BuildMetroLines(string bodyOrder, string bodyDate, string bodyLot) => new[]
            {
                // 左侧表格正文区（含顶部公司/物料信息跨过右侧说明区顶边，还原真实左成品/右说明分栏与同行合并行）
                new PitStopPdfTextLine("XPO Logistics", new RectangleF(0.21f, 0.14f, 0.12f, 0.02f)),
                new PitStopPdfTextLine("MPRO_GWL1500R_", new RectangleF(0.06f, 0.39f, 0.16f, 0.02f)),
                new PitStopPdfTextLine("Sales Unit GTIN (EAN)", new RectangleF(0.06f, 0.47f, 0.11f, 0.01f)),
                new PitStopPdfTextLine("Cust. Order No.", new RectangleF(0.18f, 0.47f, 0.07f, 0.01f)),
                new PitStopPdfTextLine("Production Date", new RectangleF(0.27f, 0.47f, 0.08f, 0.01f)),
                new PitStopPdfTextLine("Best Before Date", new RectangleF(0.38f, 0.47f, 0.08f, 0.01f)),
                new PitStopPdfTextLine("4337255297227 " + bodyOrder, new RectangleF(0.06f, 0.50f, 0.20f, 0.02f)),
                new PitStopPdfTextLine(bodyDate, new RectangleF(0.27f, 0.50f, 0.08f, 0.02f)),
                new PitStopPdfTextLine("N/A", new RectangleF(0.41f, 0.50f, 0.03f, 0.02f)),
                new PitStopPdfTextLine("Lot No.", new RectangleF(0.42f, 0.65f, 0.03f, 0.01f)),
                new PitStopPdfTextLine(bodyLot, new RectangleF(0.42f, 0.67f, 0.04f, 0.02f)),
                // 右侧说明区
                new PitStopPdfTextLine("更改内容：", new RectangleF(0.55f, 0.38f, 0.13f, 0.03f)),
                new PitStopPdfTextLine("Cust. Order No.：73843958", new RectangleF(0.55f, 0.43f, 0.33f, 0.03f)),
                new PitStopPdfTextLine("Production Date：26.12.2026", new RectangleF(0.55f, 0.47f, 0.36f, 0.03f)),
                new PitStopPdfTextLine("Carton No.：1-2到2-2", new RectangleF(0.55f, 0.52f, 0.27f, 0.03f)),
                new PitStopPdfTextLine("Lot No.：2BXII", new RectangleF(0.55f, 0.57f, 0.18f, 0.03f)),
            };

            // 1. 全部一致：Cust. Order No.、Production Date、Lot No. 自动列对齐比对全部通过
            var consistent = PitStopSerialParserService.AnalyzePo(
                BuildMetroLines("73843958", "26.12.2026", "2BXII"), RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(consistent.HasDetectedPo);
            Assert.Equal(PitStopPoStatus.Consistent, consistent.Status);
            Assert.Equal(new[] { "73843958" }, consistent.BodyValues);
            Assert.Equal(new[] { "73843958" }, consistent.InstructionValues);
            Assert.Equal(2, consistent.AdditionalChecks.Count);
            var dateCheck = Assert.Single(consistent.AdditionalChecks, c => c.FieldName == "生产日期");
            var lotCheck = Assert.Single(consistent.AdditionalChecks, c => c.FieldName == "批号");
            Assert.Equal(PitStopPoStatus.Consistent, dateCheck.Status);
            Assert.Equal(new[] { "26.12.2026" }, dateCheck.BodyValues);
            Assert.Equal(PitStopPoStatus.Consistent, lotCheck.Status);
            Assert.Equal(new[] { "2BXII" }, lotCheck.BodyValues);

            // 2. 分别制造三项冲突：都能精准报出对应冲突项
            var orderMismatch = PitStopSerialParserService.AnalyzePo(
                BuildMetroLines("73843959", "26.12.2026", "2BXII"), RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.Equal(PitStopPoStatus.Mismatch, orderMismatch.Status);

            var dateMismatch = PitStopSerialParserService.AnalyzePo(
                BuildMetroLines("73843958", "25.12.2026", "2BXII"), RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.Equal(PitStopPoStatus.Mismatch,
                Assert.Single(dateMismatch.AdditionalChecks, c => c.FieldName == "生产日期").Status);

            var lotMismatch = PitStopSerialParserService.AnalyzePo(
                BuildMetroLines("73843958", "26.12.2026", "2BXI"), RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.Equal(PitStopPoStatus.Mismatch,
                Assert.Single(lotMismatch.AdditionalChecks, c => c.FieldName == "批号").Status);

            // 3. 普通英文词 "a lot of" 不应误触发批号检测
            var proseOnly = PitStopSerialParserService.ComparePo("Contains a lot of items", "更改内容：S/N: AA0001-AA0010", true);
            Assert.False(proseOnly.HasDetectedPo);
            Assert.Empty(proseOnly.AdditionalChecks);
        }

        [Fact]
        public void AnalyzePoStitchesSplitFontFragmentsIgnoresSerialLabelAndMatchesUnlabeledBodyValue()
        {
            var anchors = new[] { "更改内容", "修改内容", "铭牌尺寸" };

            PitStopPdfTextLine[] BuildSplitCorelLines(string bodyText) => new[]
            {
                new PitStopPdfTextLine(bodyText, new RectangleF(0.420f, 0.287f, 0.040f, 0.009f)),
                new PitStopPdfTextLine("铭牌尺寸：66*30mm，条码尺寸：30*8MM，", new RectangleF(0.235f, 0.434f, 0.372f, 0.027f)),
                new PitStopPdfTextLine("更改内容：", new RectangleF(0.235f, 0.499f, 0.089f, 0.027f)),
                // CorelDRAW 混排 Arial + 微软雅黑导致同一行拆为 3 段（基线差 0.001）
                new PitStopPdfTextLine("PO NO", new RectangleF(0.235f, 0.531f, 0.060f, 0.027f)),
                new PitStopPdfTextLine(".：", new RectangleF(0.294f, 0.531f, 0.022f, 0.027f)),
                new PitStopPdfTextLine("5199272-UK", new RectangleF(0.312f, 0.532f, 0.106f, 0.027f)),
                new PitStopPdfTextLine("SERIAL NO", new RectangleF(0.235f, 0.563f, 0.093f, 0.027f)),
                new PitStopPdfTextLine(".：", new RectangleF(0.327f, 0.563f, 0.022f, 0.027f)),
                new PitStopPdfTextLine("HW906UK01050127000001-HW906UK01050127000147", new RectangleF(0.343f, 0.565f, 0.477f, 0.027f))
            };

            // 1. 正文标签转曲只保留 5199272-UK，说明区同排跨字体拆段也能正确拼接并绿灯一致
            var ok = PitStopSerialParserService.AnalyzePo(BuildSplitCorelLines("5199272-UK"), RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(ok.IsAutoSplit);
            Assert.Equal(PitStopPoStatus.Consistent, ok.Status);
            Assert.Equal(new[] { "5199272-UK" }, ok.BodyValues);
            Assert.Equal(new[] { "5199272-UK" }, ok.InstructionValues);

            // 2. 若正文区仍是旧单号（未匹配 5199272-UK），必须继续保留单侧提醒防漏改，且说明区不会误读出 "SERIAL"
            var oldBody = PitStopSerialParserService.AnalyzePo(BuildSplitCorelLines("5100000-UK"), RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(oldBody.IsAutoSplit);
            Assert.Equal(PitStopPoStatus.SingleSideOnly, oldBody.Status);
            Assert.Empty(oldBody.BodyValues);
            Assert.Equal(new[] { "5199272-UK" }, oldBody.InstructionValues);
        }

        [Fact]
        public void AnalyzePo_ExtractsLotNoBesideMeasurementParenthesisAndIgnoresEmptyCustOrderHeader()
        {
            var anchors = new[] { "更改内容", "修改内容", "铭牌尺寸" };
            var lines = new[]
            {
                // 左侧外箱贴纸表格：Cust. Order No. 格留空，Production Date 填 08.01.2027，
                // 底部 Measurement L*W*H (cm) 与 Lot No. 并排且下方为 68*43*36(in CM) 与 2CI
                new PitStopPdfTextLine("MELANDRI System Srl,", new RectangleF(0.220f, 0.258f, 0.106f, 0.017f)),
                new PitStopPdfTextLine("Sales Unit GTIN (EAN)", new RectangleF(0.131f, 0.477f, 0.062f, 0.010f)),
                new PitStopPdfTextLine("Cust. Order No.", new RectangleF(0.213f, 0.477f, 0.043f, 0.010f)),
                new PitStopPdfTextLine("Production Date", new RectangleF(0.267f, 0.477f, 0.045f, 0.010f)),
                new PitStopPdfTextLine("Best Before Date", new RectangleF(0.321f, 0.477f, 0.047f, 0.010f)),
                new PitStopPdfTextLine("4337147370090", new RectangleF(0.130f, 0.501f, 0.070f, 0.015f)),
                new PitStopPdfTextLine("08.01.2027", new RectangleF(0.264f, 0.500f, 0.048f, 0.015f)),
                new PitStopPdfTextLine("N/A", new RectangleF(0.337f, 0.499f, 0.015f, 0.015f)),
                new PitStopPdfTextLine("Gross Weight (KG) Net Weight (KG)", new RectangleF(0.132f, 0.597f, 0.111f, 0.011f)),
                new PitStopPdfTextLine("Measurement L*W*H (cm)", new RectangleF(0.261f, 0.598f, 0.076f, 0.010f)),
                new PitStopPdfTextLine("Lot No.", new RectangleF(0.352f, 0.598f, 0.020f, 0.010f)),
                new PitStopPdfTextLine("13.5(KG)", new RectangleF(0.135f, 0.612f, 0.045f, 0.018f)),
                new PitStopPdfTextLine("10.2(KG)", new RectangleF(0.201f, 0.612f, 0.042f, 0.017f)),
                new PitStopPdfTextLine("68*43*36(in CM)", new RectangleF(0.258f, 0.610f, 0.081f, 0.018f)),
                new PitStopPdfTextLine("2CI", new RectangleF(0.352f, 0.612f, 0.016f, 0.017f)),
                // 右侧说明区：仅改 Production Date / Carton No. / Lot No.，不涉及 Cust. Order No.
                new PitStopPdfTextLine("更改内容：", new RectangleF(0.451f, 0.399f, 0.142f, 0.043f)),
                new PitStopPdfTextLine("Production Date：08.01.2027", new RectangleF(0.451f, 0.464f, 0.399f, 0.043f)),
                new PitStopPdfTextLine("Carton No.：1-25到25-25", new RectangleF(0.451f, 0.515f, 0.348f, 0.043f)),
                new PitStopPdfTextLine("Lot No.：2CI", new RectangleF(0.451f, 0.566f, 0.173f, 0.043f)),
                new PitStopPdfTextLine("一式一份，白色贴纸", new RectangleF(0.451f, 0.617f, 0.257f, 0.043f)),
                new PitStopPdfTextLine("尺寸：74*105MM", new RectangleF(0.451f, 0.669f, 0.238f, 0.043f))
            };

            var result = PitStopSerialParserService.AnalyzePo(lines, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(result.IsAutoSplit);
            Assert.Equal(PitStopPoStatus.NotDetected, result.Status);

            var prodDate = Assert.Single(result.AdditionalChecks, c => c.FieldName == "生产日期");
            Assert.Equal(PitStopPoStatus.Consistent, prodDate.Status);
            Assert.Equal(new[] { "08.01.2027" }, prodDate.BodyValues);

            var lotNo = Assert.Single(result.AdditionalChecks, c => c.FieldName == "批号");
            Assert.Equal(PitStopPoStatus.Consistent, lotNo.Status);
            Assert.Equal(new[] { "2CI" }, lotNo.BodyValues);
            Assert.Equal(new[] { "2CI" }, lotNo.InstructionValues);
        }

        [Fact]
        public void AnalyzePo_StopsAtWrappedBestBeforeHeaderBesideProductionDate()
        {
            var anchors = new[] { "更改内容", "修改内容", "铭牌尺寸" };
            var lines = new[]
            {
                new PitStopPdfTextLine("XPO Logistics,", new RectangleF(0.24f, 0.22f, 0.10f, 0.015f)),
                new PitStopPdfTextLine("Sales Unit GTIN (EAN)", new RectangleF(0.09f, 0.45f, 0.10f, 0.01f)),
                new PitStopPdfTextLine("Cust. Order No.", new RectangleF(0.21f, 0.45f, 0.07f, 0.01f)),
                new PitStopPdfTextLine("Production Date", new RectangleF(0.30f, 0.45f, 0.07f, 0.01f)),
                new PitStopPdfTextLine("Best Before", new RectangleF(0.38f, 0.45f, 0.05f, 0.01f)),
                new PitStopPdfTextLine("Date", new RectangleF(0.38f, 0.46f, 0.02f, 0.01f)),
                new PitStopPdfTextLine("4337255297128 73843958", new RectangleF(0.09f, 0.48f, 0.19f, 0.015f)),
                new PitStopPdfTextLine("26.12.2026", new RectangleF(0.30f, 0.48f, 0.06f, 0.015f)),
                new PitStopPdfTextLine("N/A", new RectangleF(0.40f, 0.48f, 0.02f, 0.015f)),
                new PitStopPdfTextLine("Lot No.", new RectangleF(0.40f, 0.58f, 0.04f, 0.01f)),
                new PitStopPdfTextLine("2BXII", new RectangleF(0.40f, 0.60f, 0.04f, 0.015f)),
                new PitStopPdfTextLine("更改内容：", new RectangleF(0.49f, 0.32f, 0.15f, 0.04f)),
                new PitStopPdfTextLine("Cust. Order No:73843958", new RectangleF(0.49f, 0.37f, 0.37f, 0.04f)),
                new PitStopPdfTextLine("Production Date：26.12.2026", new RectangleF(0.49f, 0.41f, 0.42f, 0.04f)),
                new PitStopPdfTextLine("Lot No.：2BXII", new RectangleF(0.49f, 0.49f, 0.21f, 0.04f))
            };

            var result = PitStopSerialParserService.AnalyzePo(lines, RectangleF.Empty, RectangleF.Empty, anchors);
            Assert.True(result.IsAutoSplit);
            Assert.Equal(PitStopPoStatus.Consistent, result.Status);
            Assert.Equal(new[] { "73843958" }, result.BodyValues);

            var prodDate = Assert.Single(result.AdditionalChecks, c => c.FieldName == "生产日期");
            Assert.Equal(PitStopPoStatus.Consistent, prodDate.Status);
            Assert.Equal(new[] { "26.12.2026" }, prodDate.BodyValues);
            Assert.Equal(new[] { "26.12.2026" }, prodDate.InstructionValues);

            var lotNo = Assert.Single(result.AdditionalChecks, c => c.FieldName == "批号");
            Assert.Equal(PitStopPoStatus.Consistent, lotNo.Status);
        }
    }
}
