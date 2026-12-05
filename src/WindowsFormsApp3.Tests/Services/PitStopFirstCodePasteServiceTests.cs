using System;
using System.Threading;
using System.Windows.Forms;
using WindowsFormsApp3.Services;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class PitStopFirstCodePasteServiceTests
    {
        [StaFact]
        public void PasteInsertsOrReplacesOnlyTheCurrentSelectionAndCanBeUndone()
        {
            using var editor = new TextBox { Text = "前缀[占位]后缀" };
            var handle = editor.Handle;
            editor.Select(3, 2);

            var result = PitStopFirstCodePasteService.PasteNativeSelection("AA0051", handle, () => true,
                CancellationToken.None);

            Assert.Equal(PitStopPasteResult.Pasted, result);
            Assert.Equal("前缀[AA0051]后缀", editor.Text);
            editor.Undo();
            Assert.Equal("前缀[占位]后缀", editor.Text);

            editor.Select(2, 0);
            Assert.Equal(PitStopPasteResult.Pasted, PitStopFirstCodePasteService.PasteNativeSelection("AA0051", handle,
                () => true, CancellationToken.None));
            Assert.Equal("前缀AA0051[占位]后缀", editor.Text);
        }

        [StaFact]
        public void PasteSkipsTargetThatLostFocusOrCannotAcceptTheEntireCode()
        {
            using var editor = new TextBox { Text = "原文" };
            var handle = editor.Handle;
            editor.SelectAll();
            Assert.Equal(PitStopPasteResult.TargetChanged, PitStopFirstCodePasteService.PasteNativeSelection("AA0051",
                handle, () => false, CancellationToken.None));
            Assert.Equal("原文", editor.Text);

            editor.MaxLength = 4;
            Assert.Equal(PitStopPasteResult.SelectionUnavailable, PitStopFirstCodePasteService.PasteNativeSelection(
                "AA0051", handle, () => true, CancellationToken.None));
            Assert.Equal("原文", editor.Text);
        }

        [Theory]
        [InlineData("Enfocus PitStop Pro", true)]
        [InlineData("Enfocus 动作列表编辑器 - PitStopBridgeQA0051", true)]
        [InlineData("Enfocus Action List Editor - QA", true)]
        [InlineData("Enfocus 检查器", true)]
        [InlineData("Enfocus Inspector", true)]
        [InlineData("动作列表", true)]
        [InlineData("添加对象", true)]
        [InlineData("全局更改", true)]
        [InlineData("查找和替换文本", true)]
        [InlineData("Add Object", true)]
        [InlineData("PitStop Pro.pdf - Adobe Acrobat (64-bit)", false)]
        [InlineData("PitStop Pro.pdf", false)]
        [InlineData("查找", false)]
        [InlineData("另存为", false)]
        public void RecognizesPitStopEditorsWithoutTreatingThePdfTitleAsAnEditor(string title, bool expected)
        {
            Assert.Equal(expected, PitStopFirstCodePasteService.HasEditorCaption(title));
        }

        [Theory]
        [InlineData(41904, 2479, true, true)]
        [InlineData(41904, 2479, false, false)]
        [InlineData(41904, 10000, true, false)]
        [InlineData(41905, 2479, true, false)]
        public void LinkedPasteUsesBridgePrecisionAndRequiresVerifiedEditorContext(
            int pid, int extraTicks, bool verifiedContext, bool expected)
        {
            var bridgeTime = new DateTime(2026, 12, 5, 1, 35, 1, 289, DateTimeKind.Utc);
            var state = new AcrobatActiveDocState
            {
                SchemaVersion = 1,
                Seq = 5,
                AcrobatPid = 41904,
                SessionId = Guid.NewGuid(),
                WindowHandle = "0x1D0F6C",
                ProcessStartUtc = bridgeTime
            };
            Assert.Equal(expected, PitStopFirstCodePasteService.MatchesSourceContext(state,
                (pid, 1185876, bridgeTime.AddTicks(extraTicks)), () => verifiedContext));
        }

        [Theory]
        [InlineData("原值", "原值AA00", false)]
        [InlineData("AA0051", "AA0051", false)]
        [InlineData("AA0051", "AA0051AA00", false)]
        [InlineData("前缀后缀", "前缀AA0051后缀", true)]
        [InlineData("原值", "AA0051", true)]
        [InlineData(null, "AA0051", false)]
        public void UnicodeFallbackRequiresEvidenceOfACompleteNewCode(string before, string after, bool expected)
        {
            Assert.Equal(expected, PitStopFirstCodePasteService.HasVerifiedUnicodeInsertion(before, after, "AA0051"));
        }
    }
}
