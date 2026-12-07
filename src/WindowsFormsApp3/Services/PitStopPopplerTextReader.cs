using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Services
{
    internal static class PitStopPopplerTextReader
    {
        public static async Task<PitStopPdfPageText> RecoverAsync(string path, PitStopPdfPageText page, CancellationToken token)
        {
            // 坐标回退可能包含 PDF 的不可见文字层，其结果只能用于人工复核。
            if (page.Lines.Count > 0 && !page.Lines.Any(line => line.Text.IndexOf('\uFFFD') >= 0))
                return page;

            string executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "poppler", "bin", "pdftotext.exe");
            if (!File.Exists(executable))
                return page;

            string output = Path.Combine(Path.GetTempPath(), $"PitStop-text-{Guid.NewGuid():N}.xml");
            string args = FormattableString.Invariant(
                $"-q -f {page.PageNumber} -l {page.PageNumber} -enc UTF-8 -cropbox -bbox-layout \"{path}\" \"{output}\"");
            try
            {
                using (var process = Process.Start(new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                }))
                {
                    if (process == null)
                        return page;
                    try
                    {
                        var error = process.StandardError.ReadToEndAsync();
                        if (await Task.WhenAny(error, Task.Delay(TimeSpan.FromSeconds(4), token)).ConfigureAwait(false) != error)
                        {
                            token.ThrowIfCancellationRequested();
                            return page;
                        }
                        token.ThrowIfCancellationRequested();
                        if (!process.WaitForExit(500) || process.ExitCode != 0)
                            return page;

                        using (var stream = File.OpenRead(output))
                        {
                            var recovered = ReadLayout(stream, page);
                            return recovered.Lines.Count == 0 ? page : recovered;
                        }
                    }
                    finally
                    {
                        if (!process.HasExited)
                        {
                            try { process.Kill(); }
                            catch (InvalidOperationException) { }
                            catch (System.ComponentModel.Win32Exception) { }
                            process.WaitForExit(500);
                        }
                    }
                }
            }
            catch (Exception error) when (error is IOException || error is XmlException ||
                error is UnauthorizedAccessException || error is System.ComponentModel.Win32Exception)
            {
                LogHelper.Debug("PitStop Poppler 文字回退失败：" + error.Message);
                return page;
            }
            finally
            {
                try { File.Delete(output); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static PitStopPdfPageText ReadLayout(Stream xml, PitStopPdfPageText expected)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                MaxCharactersInDocument = 16 * 1024 * 1024
            };
            using (var reader = XmlReader.Create(xml, settings))
            {
                var pages = XDocument.Load(reader).Descendants().Where(element => element.Name.LocalName == "page").Take(2).ToArray();
                if (pages.Length != 1)
                    return expected;

                var page = pages[0];
                if (!ReadNumber(page, "width", out float width) || !ReadNumber(page, "height", out float height) ||
                    width <= 0 || height <= 0 || Math.Abs(width - expected.Size.Width) > 0.5f ||
                    Math.Abs(height - expected.Size.Height) > 0.5f)
                    return expected;

                var lines = new List<PitStopPdfTextLine>();
                const float edgeTolerance = 0.05f;
                foreach (var line in page.Descendants().Where(element => element.Name.LocalName == "line"))
                {
                    if (!ReadNumber(line, "xMin", out float left) || !ReadNumber(line, "yMin", out float top) ||
                        !ReadNumber(line, "xMax", out float right) || !ReadNumber(line, "yMax", out float bottom) ||
                        left < -edgeTolerance || top < -edgeTolerance || right > width + edgeTolerance ||
                        bottom > height + edgeTolerance || right <= left || bottom <= top)
                        continue;

                    string text = string.Join(" ", line.Elements().Where(word => word.Name.LocalName == "word")
                        .Select(word => word.Value.Trim()));
                    if (!string.IsNullOrWhiteSpace(text) && text.IndexOf('\uFFFD') < 0)
                    {
                        float normLeft = Math.Max(0f, Math.Min(1f, left / width));
                        float normTop = Math.Max(0f, Math.Min(1f, top / height));
                        float normRight = Math.Max(normLeft, Math.Min(1f, right / width));
                        float normBottom = Math.Max(normTop, Math.Min(1f, bottom / height));
                        lines.Add(new PitStopPdfTextLine(text, RectangleF.FromLTRB(normLeft, normTop, normRight, normBottom)));
                    }
                }
                return new PitStopPdfPageText(expected.PageNumber, expected.TotalPages, expected.Size,
                    lines.OrderBy(line => line.Bounds.Top).ThenBy(line => line.Bounds.Left).ToArray(), true,
                    expected.FinishedSize);
            }
        }

        private static bool ReadNumber(XElement element, string attribute, out float value) =>
            float.TryParse((string)element.Attribute(attribute), NumberStyles.Float, CultureInfo.InvariantCulture,
                out value) && !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
