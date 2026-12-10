using System.Collections.Generic;
using System.Drawing;

namespace WindowsFormsApp3.Models
{
    public sealed class PitStopPdfPageText
    {
        internal PitStopPdfPageText(int pageNumber, int totalPages, SizeF size, IReadOnlyList<PitStopPdfTextLine> lines,
            bool isPopplerFallback = false, PitStopFinishedPageSize finishedSize = default)
        {
            PageNumber = pageNumber;
            TotalPages = totalPages;
            Size = size;
            Lines = lines;
            IsPopplerFallback = isPopplerFallback;
            FinishedSize = finishedSize;
        }

        public int PageNumber { get; }
        public int TotalPages { get; }
        public SizeF Size { get; }
        public IReadOnlyList<PitStopPdfTextLine> Lines { get; }
        public bool IsPopplerFallback { get; }
        internal PitStopFinishedPageSize FinishedSize { get; }
    }

    public sealed class PitStopPdfTextSpan
    {
        internal PitStopPdfTextSpan(string text, RectangleF bounds, string fontName, float? fontSizePt,
            float? charSpacingPt = null)
        {
            Text = text;
            Bounds = bounds;
            FontName = fontName;
            FontSizePt = fontSizePt;
            CharSpacingPt = charSpacingPt;
        }

        public string Text { get; }
        public RectangleF Bounds { get; }
        public string FontName { get; }
        public float? FontSizePt { get; }
        /// <summary>成品文字有效字符间距（pt，正值为加宽、负值为收紧、0 为默认字距）。</summary>
        public float? CharSpacingPt { get; }
    }

    public sealed class PitStopPdfTextLine
    {
        internal PitStopPdfTextLine(string text, RectangleF bounds, IReadOnlyList<PitStopPdfTextSpan> spans = null)
        {
            Text = text;
            Bounds = bounds;
            Spans = spans ?? System.Array.Empty<PitStopPdfTextSpan>();
        }

        public string Text { get; }
        // 坐标以旋转后的可见 CropBox 左上角为原点，归一化到 0 到 1。
        public RectangleF Bounds { get; }
        public IReadOnlyList<PitStopPdfTextSpan> Spans { get; }
    }
}
