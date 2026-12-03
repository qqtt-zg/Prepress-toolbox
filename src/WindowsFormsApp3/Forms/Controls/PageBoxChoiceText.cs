using WindowsFormsApp3.Models;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Forms.Controls
{
    internal static class PageBoxChoiceText
    {
        private static double DisplayMm(double points) =>
            PdfTools.GetPageDimensionForDisplay(points * 25.4 / 72);

        private static string Size(BoxDimension box) =>
            $"{DisplayMm(box.Width):0.#}×{DisplayMm(box.Height):0.#}";

        internal static string Format(PageBoxInfo page, PdfPageBoxSource source,
            string mediaFinishedSize = null, string cropFinishedSize = null)
        {
            bool media = source == PdfPageBoxSource.MediaBox;
            var box = media ? page.MediaBox : page.CropBox;
            if (!string.IsNullOrEmpty(mediaFinishedSize) && !string.IsNullOrEmpty(cropFinishedSize))
            {
                string mediaText = mediaFinishedSize.Replace("x", "×");
                string cropText = cropFinishedSize.Replace("x", "×");
                if (mediaText != cropText) return media ? mediaText : cropText;
            }

            // 成品尺寸可能因长边在前或舍入而相同，此时展示原框宽高。
            string mediaSize = Size(page.MediaBox);
            string cropSize = Size(page.CropBox);
            if (mediaSize != cropSize)
            {
                string size = media ? mediaSize : cropSize;
                return string.IsNullOrEmpty(mediaFinishedSize) ? size : $"框 {size}";
            }

            return mediaSize;
        }
    }
}
