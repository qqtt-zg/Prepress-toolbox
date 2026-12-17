using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using iText.Kernel.Pdf;
using WindowsFormsApp3.Models;
using PdfRectangle = iText.Kernel.Geom.Rectangle;

namespace WindowsFormsApp3.Services
{
    internal static class PitStopFinishedSizeService
    {
        internal const double ToleranceMm = 0.1;
        private static readonly int[] AllowedIncreasesMm = { 0, 3, 4 };
        private static readonly Regex SizeLabel = new Regex(
            @"(?<![\p{L}\p{N}])(?<label>(?:(?:外箱|纸箱|内箱|彩盒|产品|机身|流水号)?(?:条码贴纸|条码标签|贴纸|标签|铭牌)|(?:外箱|纸箱|内箱|彩盒|产品|机身|流水号)条码|成品|条码)?尺寸)[ \t]*(?:为[ \t]*)?:?[ \t]*(?<width>\d+(?:\.\d+)?)[ \t]*[x×*][ \t]*(?<height>\d+(?:\.\d+)?)[ \t]*(?<unit>mm|毫米|cm|厘米)(?![A-Z0-9])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150));
        private static readonly Regex BareSpecSize = new Regex(
            @"(?<![\d.])(?<width>\d+(?:\.\d+)?)[ \t]*[x×*][ \t]*(?<height>\d+(?:\.\d+)?)[ \t]*(?<unit>mm|毫米|cm|厘米)(?![A-Z0-9])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150));

        internal static SizeF? FindExpectedSizeFromSpec(string specText)
        {
            if (string.IsNullOrWhiteSpace(specText))
                return null;

            SizeF? labeled = FindExpectedSize(new[] { specText });
            if (labeled.HasValue)
                return labeled;

            string normalized = specText.Normalize(NormalizationForm.FormKC);
            var candidates = BareSpecSize.Matches(normalized).Cast<Match>()
                .Select(match =>
                {
                    string unit = match.Groups["unit"].Value;
                    float scale = unit.Equals("cm", StringComparison.OrdinalIgnoreCase) || unit == "厘米" ? 10f : 1f;
                    return TryParseTarget(match.Groups["width"].Value, match.Groups["height"].Value, out SizeF parsed)
                        ? new SizeF(parsed.Width * scale, parsed.Height * scale)
                        : SizeF.Empty;
                })
                .Where(size => IsDimension(size.Width) && IsDimension(size.Height))
                .Distinct()
                .ToArray();
            return candidates.Length == 1 ? candidates[0] : (SizeF?)null;
        }

        internal static SizeF? FindExpectedSize(IEnumerable<string> lines)
        {
            var sizes = lines.SelectMany(line => SizeLabel.Matches(line.Normalize(NormalizationForm.FormKC)).Cast<Match>())
                .Select(match =>
                {
                    var unit = match.Groups["unit"].Value;
                    var scale = unit.Equals("cm", StringComparison.OrdinalIgnoreCase) || unit == "厘米" ? 10f : 1f;
                    var size = TryParseTarget(match.Groups["width"].Value, match.Groups["height"].Value, out SizeF parsed)
                        ? new SizeF(parsed.Width * scale, parsed.Height * scale) : SizeF.Empty;
                    var label = match.Groups["label"].Value;
                    int priority = label == "条码尺寸" ? 0 : label == "尺寸" ? 1 : 2;
                    return (Size: size, Priority: priority);
                })
                .Where(candidate => IsDimension(candidate.Size.Width) && IsDimension(candidate.Size.Height))
                .ToArray();
            if (sizes.Length == 0)
                return null;

            int priority = sizes.Max(candidate => candidate.Priority);
            var preferred = sizes.Where(candidate => candidate.Priority == priority).Select(candidate => candidate.Size)
                .Distinct().ToArray();
            return preferred.Length == 1 ? preferred[0] : (SizeF?)null;
        }

        internal static bool TryParseTarget(string width, string height, out SizeF millimeters)
        {
            millimeters = SizeF.Empty;
            if (!float.TryParse(width, NumberStyles.Float, CultureInfo.InvariantCulture, out float w) ||
                !float.TryParse(height, NumberStyles.Float, CultureInfo.InvariantCulture, out float h) ||
                !IsDimension(w) || !IsDimension(h))
                return false;

            millimeters = new SizeF(w, h);
            return true;
        }

        internal static (int TotalPages, PitStopFinishedPageSize PageSize) ReadSavedDocument(string path, int pageNumber)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new PdfReader(stream);
            using var pdf = new PdfDocument(reader);
            int totalPages = pdf.GetNumberOfPages();
            // 编辑后可能删除了原先读取的页。此时仍能核对总页数。
            return (totalPages, pageNumber >= 1 && pageNumber <= totalPages
                ? ReadPageBox(pdf.GetPage(pageNumber)) : default);
        }

        internal static PitStopFinishedPageSize ReadPageBox(PdfPage page)
        {
            var media = page.GetMediaBox();
            var crop = page.GetCropBox() ?? media;
            if (page.GetPdfObject().ContainsKey(PdfName.TrimBox))
            {
                var trim = page.GetPdfObject().GetAsArray(PdfName.TrimBox);
                if (trim == null || trim.Size() != 4 || Enumerable.Range(0, 4).Any(i => trim.GetAsNumber(i) == null))
                    return new PitStopFinishedPageSize(SizeF.Empty, "TrimBox");

                var bounds = trim.ToRectangle();
                if (!Contains(media, bounds) || !Contains(crop, bounds))
                    return new PitStopFinishedPageSize(SizeF.Empty, "TrimBox");
                return Measure(page, bounds, "TrimBox");
            }

            if (crop != null && media != null && !(Contains(media, crop) && Contains(crop, media)))
                return Contains(media, crop) ? Measure(page, crop, "CropBox") :
                    new PitStopFinishedPageSize(SizeF.Empty, "CropBox");
            return Measure(page, media, "MediaBox");
        }

        internal static int? MatchAllowedIncrease(SizeF expected, SizeF actual)
        {
            if (!IsDimension(expected.Width) || !IsDimension(expected.Height) ||
                !IsDimension(actual.Width) || !IsDimension(actual.Height))
                return null;

            foreach (int increase in AllowedIncreasesMm)
            {
                SizeF allowed = Expand(expected, increase);
                if ((WithinTolerance(allowed.Width, actual.Width) && WithinTolerance(allowed.Height, actual.Height)) ||
                    (WithinTolerance(allowed.Width, actual.Height) && WithinTolerance(allowed.Height, actual.Width)))
                    return increase;
            }
            return null;
        }

        internal static string FormatAllowedSizes(SizeF expected) =>
            string.Join(" / ", AllowedIncreasesMm.Select(increase => Format(Expand(expected, increase))));

        internal static string Format(SizeF size) =>
            FormattableString.Invariant($"{size.Width:0.##} × {size.Height:0.##} mm");

        private static SizeF Expand(SizeF size, int increase) =>
            new SizeF(size.Width + increase, size.Height + increase);

        private static PitStopFinishedPageSize Measure(PdfPage page, PdfRectangle box, string name)
        {
            float unit = page.GetPdfObject().GetAsNumber(PdfName.UserUnit)?.FloatValue() ?? 1f;
            if (box == null || !IsDimension(unit))
                return new PitStopFinishedPageSize(SizeF.Empty, name);

            float width = box.GetWidth() * unit * (25.4f / 72);
            float height = box.GetHeight() * unit * (25.4f / 72);
            if (!IsDimension(width) || !IsDimension(height))
                return new PitStopFinishedPageSize(SizeF.Empty, name);

            bool rotated = page.GetRotation() == 90 || page.GetRotation() == 270;
            return new PitStopFinishedPageSize(rotated ? new SizeF(height, width) : new SizeF(width, height), name);
        }

        private static bool Contains(PdfRectangle outer, PdfRectangle inner)
        {
            const float boxRounding = 0.01f;
            return outer != null && inner != null &&
                outer.GetLeft() <= inner.GetLeft() + boxRounding &&
                outer.GetBottom() <= inner.GetBottom() + boxRounding &&
                outer.GetRight() >= inner.GetRight() - boxRounding &&
                outer.GetTop() >= inner.GetTop() - boxRounding;
        }

        private static bool WithinTolerance(float expected, float actual) =>
            Math.Abs((double)expected - actual) <= ToleranceMm + 0.00001;

        private static bool IsDimension(float value) => value > 0 && !float.IsInfinity(value);
    }
}
