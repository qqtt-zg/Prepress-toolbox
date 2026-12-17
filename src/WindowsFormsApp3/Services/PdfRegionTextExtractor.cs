using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using iText.Kernel.Exceptions;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Utils;
using PdfRectangle = iText.Kernel.Geom.Rectangle;

namespace WindowsFormsApp3.Services
{
    public static class PdfRegionTextExtractor
    {
        public static PitStopPdfPageText Read(string path, int pageNumber, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new PdfReader(stream))
            using (var document = new PdfDocument(reader))
            {
                return ReadPageFromOpenDocument(document, pageNumber, cancellationToken);
            }
        }

        /// <summary>
        /// 单次打开 PDF 同时读取总页数、成品页面框与多页文字（首/第2/末页），
        /// 避免局域网共享或大文件在核对时反复打开 4 次 PdfReader 造成数秒延迟。
        /// </summary>
        internal static (int TotalPages, PitStopFinishedPageSize PageSize, Dictionary<int, PitStopPdfPageText> Pages)
            ReadDocumentSnapshot(
                string path,
                int boxPageNumber,
                bool readFirstPage,
                bool readSecondPage,
                bool readLastPage,
                CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new PdfReader(stream))
            using (var document = new PdfDocument(reader))
            {
                int totalPages = document.GetNumberOfPages();
                var pageSize = boxPageNumber >= 1 && boxPageNumber <= totalPages
                    ? PitStopFinishedSizeService.ReadPageBox(document.GetPage(boxPageNumber))
                    : default;

                var pages = new Dictionary<int, PitStopPdfPageText>();
                if (totalPages > 0)
                {
                    if (readFirstPage)
                        pages[1] = ReadPageFromOpenDocument(document, 1, cancellationToken);
                    if (readLastPage && !pages.ContainsKey(totalPages))
                        pages[totalPages] = ReadPageFromOpenDocument(document, totalPages, cancellationToken);
                    if (readSecondPage && totalPages >= 2 && !pages.ContainsKey(2))
                        pages[2] = ReadPageFromOpenDocument(document, 2, cancellationToken);
                }

                return (totalPages, pageSize, pages);
            }
        }

        private static PitStopPdfPageText ReadPageFromOpenDocument(
            PdfDocument document,
            int pageNumber,
            CancellationToken cancellationToken)
        {
            int totalPages = document.GetNumberOfPages();
            if (pageNumber < 1 || pageNumber > totalPages)
                throw new ArgumentOutOfRangeException(nameof(pageNumber));

            var page = document.GetPage(pageNumber);
            var crop = page.GetCropBox();
            int rotation = page.GetRotation();
            float userUnit = page.GetPdfObject().GetAsNumber(PdfName.UserUnit)?.FloatValue() ?? 1f;
            var listener = new TextListener(crop, rotation, userUnit, cancellationToken);
            var processor = new PdfCanvasProcessor(listener);
            listener.GraphicsState = processor.GetGraphicsState;
            IReadOnlyList<PitStopPdfTextLine> lines;
            try
            {
                processor.ProcessPageContent(page);
                lines = listener.BuildLines();
            }
            catch (PdfException error)
            {
                LogHelper.Debug("PitStop 无法读取本页文字层：" + error.Message);
                lines = Array.Empty<PitStopPdfTextLine>();
            }
            cancellationToken.ThrowIfCancellationRequested();
            float scale = userUnit > 0 ? userUnit : 1f;
            bool rotated = rotation == 90 || rotation == 270;
            var size = rotated ? new SizeF(crop.GetHeight() * scale, crop.GetWidth() * scale) :
                new SizeF(crop.GetWidth() * scale, crop.GetHeight() * scale);
            return new PitStopPdfPageText(pageNumber, totalPages, size, lines,
                finishedSize: PitStopFinishedSizeService.ReadPageBox(page));
        }

        private sealed class TextListener : IEventListener
        {
            private readonly PdfRectangle _crop;
            private readonly int _rotation;
            private readonly float _userUnit;
            private readonly CancellationToken _cancellationToken;
            private readonly List<Fragment> _fragments = new List<Fragment>();

            public Func<CanvasGraphicsState> GraphicsState { get; set; }

            public TextListener(PdfRectangle crop, int rotation, float userUnit, CancellationToken cancellationToken)
            {
                _crop = crop;
                _rotation = rotation;
                _userUnit = userUnit > 0 ? userUnit : 1f;
                _cancellationToken = cancellationToken;
                if (_crop.GetWidth() <= 0 || _crop.GetHeight() <= 0)
                    throw new InvalidDataException("PDF 的可见页面尺寸无效。");
            }

            public ICollection<EventType> GetSupportedEvents() => new[] { EventType.RENDER_TEXT };

            public void EventOccurred(IEventData data, EventType type)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                if (!(data is TextRenderInfo info))
                    return;
                int mode = info.GetTextRenderMode() % 4;
                var state = GraphicsState();
                bool fills = mode != 1 && mode != 3 && state.GetFillOpacity() > 0;
                bool strokes = mode != 0 && mode != 3 && state.GetStrokeOpacity() > 0;
                if (!fills && !strokes)
                    return;

                var baseline = info.GetBaseline();
                var direction = baseline.GetEndPoint().Subtract(baseline.GetStartPoint());
                if (direction.Length() <= 0.01f)
                    return;

                var ascent = info.GetAscentLine();
                var descent = info.GetDescentLine();
                var corners = new[] { ascent.GetStartPoint(), ascent.GetEndPoint(),
                    descent.GetStartPoint(), descent.GetEndPoint() }.Select(Project).ToArray();
                var bounds = RectangleF.FromLTRB(corners.Min(point => point.X), corners.Min(point => point.Y),
                    corners.Max(point => point.X), corners.Max(point => point.Y));
                // 跨出可见区域的片段无法证明其中每个字符都可见，留给框选复核。
                if (bounds.Left < -0.0001f || bounds.Top < -0.0001f ||
                    bounds.Right > 1.0001f || bounds.Bottom > 1.0001f)
                    return;

                string text = info.GetText();
                if (!string.IsNullOrEmpty(text))
                {
                    string fontName = ExtractFontName(info);
                    float? fontSizePt = ExtractFontSizePt(info, state, _userUnit);
                    var unitDirection = direction.Normalize();
                    float renderedTcUserUnits = ComputeRenderedCharSpacing(info, state);
                    var intraSpacingPt = ExtractIntraFragmentSpacingPt(info, unitDirection, _userUnit);
                    _fragments.Add(new Fragment(text, bounds, baseline, unitDirection,
                        info.GetSingleSpaceWidth(), fontName, fontSizePt, renderedTcUserUnits, _userUnit, intraSpacingPt));
                }
            }

            private static float ComputeRenderedCharSpacing(TextRenderInfo info, CanvasGraphicsState state)
            {
                float tc = info.GetCharSpacing();
                if (Math.Abs(tc) < 1e-6f || float.IsNaN(tc) || float.IsInfinity(tc))
                    return 0f;
                var transform = info.GetTextMatrix().Multiply(state.GetCtm());
                double xx = transform.Get(Matrix.I11);
                double xy = transform.Get(Matrix.I12);
                double horizScale = Math.Sqrt(xx * xx + xy * xy);
                float tz = info.GetHorizontalScaling();
                double tzFactor = tz > 0 && !float.IsInfinity(tz) ? tz / 100.0 : 1.0;
                double rendered = tc * tzFactor * horizScale;
                return double.IsNaN(rendered) || double.IsInfinity(rendered) ? 0f : (float)rendered;
            }

            private static List<float> ExtractIntraFragmentSpacingPt(TextRenderInfo info, Vector direction, float userUnit)
            {
                var samples = new List<float>();
                IList<TextRenderInfo> chars;
                try
                {
                    chars = info.GetCharacterRenderInfos();
                }
                catch
                {
                    return samples;
                }
                if (chars == null || chars.Count < 2)
                    return samples;

                for (int i = 0; i < chars.Count - 1; i++)
                {
                    string currentText = chars[i]?.GetText();
                    string nextText = chars[i + 1]?.GetText();
                    if (string.IsNullOrEmpty(currentText) || string.IsNullOrEmpty(nextText) ||
                        char.IsWhiteSpace(currentText[currentText.Length - 1]) ||
                        char.IsWhiteSpace(nextText[0]))
                        continue;

                    var currentBaseline = chars[i].GetBaseline();
                    var nextBaseline = chars[i + 1].GetBaseline();
                    if (currentBaseline == null || nextBaseline == null)
                        continue;

                    float currentEnd = direction.Dot(currentBaseline.GetEndPoint());
                    float nextStart = direction.Dot(nextBaseline.GetStartPoint());
                    float gapPt = (nextStart - currentEnd) * userUnit;
                    if (!float.IsNaN(gapPt) && !float.IsInfinity(gapPt))
                        samples.Add(gapPt);
                }
                return samples;
            }

            private static string ExtractFontName(TextRenderInfo info)
            {
                string raw = info.GetFont()?.GetFontProgram()?.GetFontNames()?.GetFontName();
                if (string.IsNullOrWhiteSpace(raw))
                    return null;
                raw = raw.Trim();
                // 去除 PDF 嵌入子集字体的 6 位随机大写字母前缀（如 "ABCDEF+Arial-BoldMT"）。
                if (raw.Length > 7 && raw[6] == '+')
                {
                    bool allUpper = true;
                    for (int i = 0; i < 6; i++)
                    {
                        if (raw[i] < 'A' || raw[i] > 'Z')
                        {
                            allUpper = false;
                            break;
                        }
                    }
                    if (allUpper)
                        raw = raw.Substring(7);
                }
                return raw;
            }

            private static float? ExtractFontSizePt(TextRenderInfo info, CanvasGraphicsState state, float userUnit)
            {
                // 字号取 Tf 与文本竖轴在页面坐标中的缩放。iText 会按字体度量调整
                // 上升线和下降线的间距，因此这些线用于定位文字，不用于反推字号。
                var transform = info.GetTextMatrix().Multiply(state.GetCtm());
                double yx = transform.Get(Matrix.I21);
                double yy = transform.Get(Matrix.I22);
                double pt = Math.Abs(info.GetFontSize()) * Math.Sqrt(yx * yx + yy * yy) * userUnit;
                return pt >= 0.05 && !double.IsInfinity(pt)
                    ? (float?)Math.Round(pt, 1, MidpointRounding.AwayFromZero)
                    : null;
            }

            public IReadOnlyList<PitStopPdfTextLine> BuildLines()
            {
                // 先用 PDF 坐标的基线把独立绘制的标签和值合并，再以显示坐标排序。
                var lines = new List<Fragment>();
                var row = new List<Fragment>();
                foreach (var fragment in _fragments.OrderBy(item => item.Angle)
                    .ThenBy(item => item.Cross).ThenBy(item => item.Start))
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    if (row.Count > 0 && !row[0].SharesBaseline(fragment))
                    {
                        AppendRow(row, lines);
                        row.Clear();
                    }
                    row.Add(fragment);
                }
                AppendRow(row, lines);

                return lines.OrderBy(line => line.Bounds.Top).ThenBy(line => line.Bounds.Left)
                    .Where(line => !string.IsNullOrWhiteSpace(line.Text))
                    .Select(line => new PitStopPdfTextLine(line.Text.Trim(), line.Bounds, line.BuildSpans())).ToArray();
            }

            private void AppendRow(List<Fragment> row, List<Fragment> lines)
            {
                // 同一基线容差内按文字方向排序，避免微小上下偏移颠倒两个相邻片段。
                Fragment last = null;
                foreach (var fragment in row.OrderBy(item => item.Start))
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    if (last == null || !last.TryAppend(fragment))
                    {
                        lines.Add(fragment);
                        last = fragment;
                    }
                }
            }

            private PointF Project(Vector point)
            {
                float x = (point.Get(Vector.I1) - _crop.GetLeft()) / _crop.GetWidth();
                float y = (point.Get(Vector.I2) - _crop.GetBottom()) / _crop.GetHeight();
                switch (_rotation)
                {
                    case 90: return new PointF(y, x);
                    case 180: return new PointF(1 - x, y);
                    case 270: return new PointF(1 - y, 1 - x);
                    default: return new PointF(x, 1 - y);
                }
            }
        }

        private sealed class Fragment
        {
            private sealed class SpanAccumulator
            {
                public string Text;
                public RectangleF Bounds;
                public string FontName;
                public float? FontSizePt;
                public readonly List<float> SpacingSamplesPt;
                public float? ExplicitTcPt;

                public SpanAccumulator(string text, RectangleF bounds, string fontName, float? fontSizePt,
                    List<float> spacingSamplesPt, float? explicitTcPt)
                {
                    Text = text;
                    Bounds = bounds;
                    FontName = fontName;
                    FontSizePt = fontSizePt;
                    SpacingSamplesPt = spacingSamplesPt ?? new List<float>();
                    ExplicitTcPt = explicitTcPt;
                }

                public PitStopPdfTextSpan ToSpan() =>
                    new PitStopPdfTextSpan(Text, Bounds, FontName, FontSizePt,
                        ComputeCharSpacingPt(SpacingSamplesPt, ExplicitTcPt));
            }

            private readonly float _spaceWidth;
            private readonly float _userUnit;
            private readonly List<SpanAccumulator> _spans = new List<SpanAccumulator>();

            public Fragment(string text, RectangleF bounds, LineSegment baseline, Vector direction, float spaceWidth,
                string fontName, float? fontSizePt, float renderedTcUserUnits, float userUnit,
                List<float> intraSpacingPt)
            {
                Text = text;
                Bounds = bounds;
                int angle = (int)Math.Round(Math.Atan2(direction.Get(Vector.I2), direction.Get(Vector.I1)) * 180 / Math.PI);
                // 180° 倒置文字因浮点 ±0.0 符号差异会在 -180 与 +180 间跳变，统一归一到 180° 避免同行断裂。
                Angle = angle <= -180 ? 180 : angle;
                Start = direction.Dot(baseline.GetStartPoint());
                End = direction.Dot(baseline.GetEndPoint());
                Cross = direction.Get(Vector.I1) * baseline.GetStartPoint().Get(Vector.I2) -
                    direction.Get(Vector.I2) * baseline.GetStartPoint().Get(Vector.I1);
                _spaceWidth = Math.Max(0.5f, spaceWidth);
                _userUnit = userUnit > 0 ? userUnit : 1f;
                float? explicitTcPt = Math.Abs(renderedTcUserUnits) >= 1e-5f
                    ? (float?)(renderedTcUserUnits * _userUnit)
                    : null;
                _spans.Add(new SpanAccumulator(text, bounds, fontName, fontSizePt, intraSpacingPt, explicitTcPt));
            }

            public string Text { get; private set; }
            public RectangleF Bounds { get; private set; }
            public int Angle { get; }
            public float Start { get; }
            public float End { get; private set; }
            public float Cross { get; }

            public IReadOnlyList<PitStopPdfTextSpan> BuildSpans() =>
                _spans.Select(span => span.ToSpan()).ToArray();

            public bool SharesBaseline(Fragment next) =>
                Angle == next.Angle && Math.Abs(Cross - next.Cross) <= 0.5f;

            public bool TryAppend(Fragment next)
            {
                if (Math.Abs(Start - next.Start) < 0.1f && Math.Abs(End - next.End) < 0.1f &&
                    string.Equals(Text, next.Text, StringComparison.Ordinal))
                    return true;

                float gap = next.Start - End;
                if (gap > Math.Max(_spaceWidth, next._spaceWidth) * 3)
                    return false;

                // 部分印前 PDF 会把同一串号码拆成多个绘制指令，字距在接缝略为负值。
                // 只对带流水号标签且向前延伸的编码片段放宽，完整重叠和跨行仍然保留为独立文字。
                float overlapTolerance = Math.Min(1.5f, Math.Min(_spaceWidth, next._spaceWidth) * 0.45f);
                if (gap < -0.5f && (-gap > overlapTolerance || next.Start <= Start || next.End <= End ||
                    !PitStopSerialParserService.CanJoinSplitSerial(Text, next.Text)))
                    return false;

                bool insertedSpace = gap > _spaceWidth * 0.4f && !char.IsWhiteSpace(Text[Text.Length - 1]) &&
                    !char.IsWhiteSpace(next.Text[0]);
                // 记录同字样相邻拆字片段之间的实际字距（兼容 CorelDRAW 逐字 TD/Tm 定位导出的字距）
                float? interFragmentGapPt = null;
                if (!insertedSpace && !char.IsWhiteSpace(Text[Text.Length - 1]) && !char.IsWhiteSpace(next.Text[0]))
                {
                    float gapPt = gap * _userUnit;
                    if (!float.IsNaN(gapPt) && !float.IsInfinity(gapPt))
                        interFragmentGapPt = gapPt;
                }

                if (insertedSpace)
                    Text += " ";

                Text += next.Text;
                End = Math.Max(End, next.End);
                Bounds = RectangleF.Union(Bounds, next.Bounds);
                MergeSpans(next._spans, interFragmentGapPt);
                return true;
            }

            private void MergeSpans(List<SpanAccumulator> incoming, float? interFragmentGapPt)
            {
                bool firstIncoming = true;
                foreach (var span in incoming)
                {
                    var tail = _spans.LastOrDefault();
                    if (tail != null &&
                        string.Equals(tail.FontName, span.FontName, StringComparison.Ordinal) &&
                        Nullable.Equals(tail.FontSizePt, span.FontSizePt))
                    {
                        if (firstIncoming && interFragmentGapPt.HasValue)
                            tail.SpacingSamplesPt.Add(interFragmentGapPt.Value);
                        tail.Text += span.Text;
                        tail.Bounds = RectangleF.Union(tail.Bounds, span.Bounds);
                        if (span.SpacingSamplesPt.Count > 0)
                            tail.SpacingSamplesPt.AddRange(span.SpacingSamplesPt);
                        if (!tail.ExplicitTcPt.HasValue && span.ExplicitTcPt.HasValue)
                            tail.ExplicitTcPt = span.ExplicitTcPt;
                    }
                    else
                    {
                        _spans.Add(span);
                    }
                    firstIncoming = false;
                }
            }

            private static float? ComputeCharSpacingPt(List<float> samples, float? explicitTcPt)
            {
                if (samples != null && samples.Count > 0)
                {
                    var sorted = samples.OrderBy(value => value).ToArray();
                    int mid = sorted.Length / 2;
                    float median = sorted.Length % 2 == 1
                        ? sorted[mid]
                        : (sorted[mid - 1] + sorted[mid]) * 0.5f;
                    float rounded = (float)Math.Round(median, 2, MidpointRounding.AwayFromZero);
                    return Math.Abs(rounded) < 0.01f ? 0f : rounded;
                }
                if (explicitTcPt.HasValue)
                {
                    float rounded = (float)Math.Round(explicitTcPt.Value, 2, MidpointRounding.AwayFromZero);
                    return Math.Abs(rounded) < 0.01f ? 0f : rounded;
                }
                return null;
            }
        }
    }
}
