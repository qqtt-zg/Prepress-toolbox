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

    public sealed class PitStopInfoFieldCheckResult
    {
        public string FieldName { get; internal set; }
        public PitStopPoStatus Status { get; internal set; }
        public IReadOnlyList<string> BodyValues { get; internal set; } = Array.Empty<string>();
        public IReadOnlyList<string> InstructionValues { get; internal set; } = Array.Empty<string>();
        public bool HasDetected { get; internal set; }
        public bool IsAutoSplit { get; internal set; }
    }

    public sealed class PitStopPoResult
    {
        public PitStopPoStatus Status { get; internal set; }
        public IReadOnlyList<string> BodyValues { get; internal set; }
        public IReadOnlyList<string> InstructionValues { get; internal set; }
        /// <summary>是否在文档或框选区域中实际检出了 PO 标签/值；为 false 时界面隐藏 PO 核对区。</summary>
        public bool HasDetectedPo { get; internal set; }
        public bool IsAutoSplit { get; internal set; }
        /// <summary>除 PO/订单号之外的额外双区核对结果（如生产日期、批号）。</summary>
        public IReadOnlyList<PitStopInfoFieldCheckResult> AdditionalChecks { get; internal set; } = Array.Empty<PitStopInfoFieldCheckResult>();
    }

    public sealed class PitStopSerialCounter
    {
        private static readonly Regex PageNumberToken = new Regex(
            @"\A%Page Number(?:;padding=[0-9]+)?(?:;offset=-?[0-9]+)?%\z",
            RegexOptions.CultureInvariant);
        private static readonly Regex FractionTotalSuffix = new Regex(
            @"\A(?<sep>[-/])(?<total>[1-9][0-9]*)\z",
            RegexOptions.CultureInvariant);

        internal PitStopSerialCounter(string prefix, string suffix, int width, long start, long end, bool isUnpadded = false)
        {
            Prefix = prefix;
            Suffix = suffix;
            Width = width;
            Start = start;
            End = end;
            IsUnpadded = isUnpadded;
        }

        public string Prefix { get; }
        public string Suffix { get; }
        public int Width { get; }
        public long Start { get; }
        public long End { get; }
        /// <summary>是否为不补零自然数号段（如箱号 1-100 到 100-100）。</summary>
        public bool IsUnpadded { get; }
        public long Count => End - Start + 1;
        public string FirstCode => Format(Start);
        public string SecondCode => Start < End ? Format(Start + 1) : null;
        public string LastCode => Format(End);

        /// <summary>保持当前首码与变化位定义不变，仅按人工确认的数量重新计算止码。</summary>
        public PitStopSerialCounter WithCount(long count)
        {
            if (count < 1 || count > 100000)
                throw new ArgumentOutOfRangeException(nameof(count));

            return new PitStopSerialCounter(Prefix, Suffix, Width, Start, Start + count - 1, IsUnpadded);
        }

        public long GetOffset(int firstPageValue)
        {
            if (firstPageValue < 1)
                throw new ArgumentOutOfRangeException(nameof(firstPageValue));

            return Start - firstPageValue;
        }

        public string BuildTemplate(string variable, int firstPageValue = 1, bool allowPageCountToken = true)
        {
            string effectiveSuffix = Suffix;
            // PitStop 24.03 的添加对象文本动作将页码参数保存在占位符中。
            // 从该动作复制的占位符可能带上一次任务的数字，按当前计数段重新生成。
            if (variable != null && PageNumberToken.IsMatch(variable))
            {
                long offset = GetOffset(firstPageValue);
                if (IsUnpadded)
                {
                    variable = offset == 0
                        ? "%Page Number%"
                        : FormattableString.Invariant($"%Page Number;padding=1;offset={offset}%");

                    // 1-100 到 100-100（或 1/100 到 100/100）且一式一份、从第 1 页起时，
                    // 分母正好等于总页数，输出更通用的 "%Page Number%-%Page Count%"（或 "/"）。
                    if (allowPageCountToken && offset == 0 && Start == 1 && !string.IsNullOrEmpty(Suffix))
                    {
                        var m = FractionTotalSuffix.Match(Suffix);
                        if (m.Success && long.TryParse(m.Groups["total"].Value, NumberStyles.None,
                            CultureInfo.InvariantCulture, out long total) && total == Count)
                        {
                            effectiveSuffix = m.Groups["sep"].Value + "%Page Count%";
                        }
                    }
                }
                else
                {
                    variable = FormattableString.Invariant($"%Page Number;padding={Width};offset={offset}%");
                }
            }

            return Prefix + variable + effectiveSuffix;
        }

        private string Format(long value)
        {
            string num = value.ToString(CultureInfo.InvariantCulture);
            return Prefix + (IsUnpadded ? num : num.PadLeft(Width, '0')) + Suffix;
        }
    }

    public sealed class PitStopSerialStyleInfo
    {
        public string FontName { get; internal set; }
        public float? FontSizePt { get; internal set; }
        /// <summary>成品文字有效字符间距（pt，正值为加宽、负值为收紧、0 为默认字距）。</summary>
        public float? CharSpacingPt { get; internal set; }
        public string MatchedText { get; internal set; }
        public bool IsFromProductArea { get; internal set; }
        public bool IsOutlinedOrMissing { get; internal set; }

        public bool HasStyle => !string.IsNullOrWhiteSpace(FontName) || FontSizePt.HasValue;

        public string FormatSizePt() => FontSizePt.HasValue
            ? FontSizePt.Value.ToString("0.#", CultureInfo.InvariantCulture) + " pt"
            : null;

        public string FormatCharSpacingPt()
        {
            if (!CharSpacingPt.HasValue)
                return null;
            float value = Math.Abs(CharSpacingPt.Value) < 0.005f ? 0f : CharSpacingPt.Value;
            string num = value.ToString("0.##", CultureInfo.InvariantCulture);
            return value > 0f ? $"+{num} pt" : $"{num} pt";
        }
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

    public enum PitStopBodySerialStatus
    {
        NotApplicable,
        Consistent,
        NotFound,
        Mismatch
    }

    /// <summary>成品正文区实印首码与说明区首码的双区核对结果。</summary>
    public sealed class PitStopBodySerialCheckResult
    {
        public PitStopBodySerialStatus Status { get; internal set; }
        public string BodyCode { get; internal set; }
        public string InstructionCode { get; internal set; }
        public bool HasMismatch =>
            Status == PitStopBodySerialStatus.Mismatch &&
            !string.IsNullOrWhiteSpace(BodyCode) &&
            !string.IsNullOrWhiteSpace(InstructionCode);

        public string BuildWarningMessage()
        {
            if (!HasMismatch)
                return null;
            return BodyCode.Length != InstructionCode.Length
                ? $"流水号歧义：正文实印 {BodyCode}（{BodyCode.Length}位）≠ 说明首码 {InstructionCode}（{InstructionCode.Length}位），请核对并确认放行"
                : $"流水号歧义：正文实印 {BodyCode} ≠ 说明首码 {InstructionCode}，请核对并确认放行";
        }
    }
}
