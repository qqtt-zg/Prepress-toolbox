using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WindowsFormsApp3.Models
{
    public enum PitStopPoStatus
    {
        NeedsReview,
        Consistent,
        Mismatch,
        SingleSideOnly,
        NotDetected
    }

    public sealed class PitStopPoResult
    {
        public PitStopPoStatus Status { get; internal set; }
        public IReadOnlyList<string> BodyValues { get; internal set; }
        public IReadOnlyList<string> InstructionValues { get; internal set; }
        /// <summary>是否在文档或框选区域中实际检出了 PO 标签/值；为 false 时界面隐藏 PO 核对区。</summary>
        public bool HasDetectedPo { get; internal set; }
        public bool IsAutoSplit { get; internal set; }
    }

    public sealed class PitStopSerialCounter
    {
        private static readonly Regex PageNumberToken = new Regex(
            @"\A%Page Number(?:;padding=[0-9]+)?(?:;offset=-?[0-9]+)?%\z",
            RegexOptions.CultureInvariant);

        internal PitStopSerialCounter(string prefix, string suffix, int width, long start, long end)
        {
            Prefix = prefix;
            Suffix = suffix;
            Width = width;
            Start = start;
            End = end;
        }

        public string Prefix { get; }
        public string Suffix { get; }
        public int Width { get; }
        public long Start { get; }
        public long End { get; }
        public long Count => End - Start + 1;
        public string FirstCode => Format(Start);
        public string SecondCode => Start < End ? Format(Start + 1) : null;
        public string LastCode => Format(End);

        /// <summary>保持当前首码与变化位定义不变，仅按人工确认的数量重新计算止码。</summary>
        public PitStopSerialCounter WithCount(long count)
        {
            if (count < 1 || count > 100000)
                throw new ArgumentOutOfRangeException(nameof(count));

            return new PitStopSerialCounter(Prefix, Suffix, Width, Start, Start + count - 1);
        }

        public long GetOffset(int firstPageValue)
        {
            if (firstPageValue < 1)
                throw new ArgumentOutOfRangeException(nameof(firstPageValue));

            return Start - firstPageValue;
        }

        public string BuildTemplate(string variable, int firstPageValue = 1)
        {
            // PitStop 24.03 的添加对象文本动作将页码参数保存在占位符中。
            // 从该动作复制的占位符可能带上一次任务的数字，按当前计数段重新生成。
            if (variable != null && PageNumberToken.IsMatch(variable))
                variable = FormattableString.Invariant($"%Page Number;padding={Width};offset={GetOffset(firstPageValue)}%");

            return Prefix + variable + Suffix;
        }

        private string Format(long value) =>
            Prefix + value.ToString(CultureInfo.InvariantCulture).PadLeft(Width, '0') + Suffix;
    }

    public sealed class PitStopSerialStyleInfo
    {
        public string FontName { get; internal set; }
        public float? FontSizePt { get; internal set; }
        public string MatchedText { get; internal set; }
        public bool IsFromProductArea { get; internal set; }
        public bool IsOutlinedOrMissing { get; internal set; }

        public bool HasStyle => !string.IsNullOrWhiteSpace(FontName) || FontSizePt.HasValue;

        public string FormatSizePt() => FontSizePt.HasValue
            ? FontSizePt.Value.ToString("0.#", CultureInfo.InvariantCulture) + " pt"
            : null;
    }

    public sealed class PitStopSerialExtractResult
    {
        public string FirstCode { get; internal set; }
        public string CopyableFirstCode { get; internal set; }
        public string LastCode { get; internal set; }
        public string DetectedPrefix { get; internal set; }
        public int CopiesPerNumber { get; internal set; }
        public PitStopSerialCounter Selected { get; internal set; }
        public IReadOnlyList<PitStopSerialCounter> Candidates { get; internal set; }
        public IReadOnlyList<PitStopSerialCounter> Suggestions { get; internal set; }
        public string Warning { get; internal set; }
        public long? OutputPieces => Selected?.Count * CopiesPerNumber;
    }
}
