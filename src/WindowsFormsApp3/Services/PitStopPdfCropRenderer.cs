using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Services
{
    internal static class PitStopPdfCropRenderer
    {
        private static string Executable => Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "poppler", "bin", "pdftoppm.exe");
        public static bool IsAvailable => File.Exists(Executable);

        public static async Task<Bitmap> RenderAsync(string path, PitStopPdfPageText page, RectangleF area,
            CancellationToken token)
        {
            if (!IsAvailable)
                throw new FileNotFoundException("未找到 Poppler 裁片工具。");

            const int dpi = 400;
            var crop = PixelArea(page.Size, area, dpi);
            string prefix = Path.Combine(Path.GetTempPath(), $"PitStop-PDF-{Guid.NewGuid():N}");
            string png = prefix + ".png";
            string args = FormattableString.Invariant(
                $"-f {page.PageNumber} -l {page.PageNumber} -r {dpi} -cropbox -x {crop.Left} -y {crop.Top} -W {crop.Width} -H {crop.Height} -singlefile -png \"{path}\" \"{prefix}\"");
            try
            {
                using (var process = Process.Start(new ProcessStartInfo
                {
                    FileName = Executable,
                    Arguments = args,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                }))
                {
                    if (process == null)
                        throw new IOException("无法启动 PDF 裁片工具。");
                    try
                    {
                        var done = Task.WhenAll(process.StandardError.ReadToEndAsync(), process.StandardOutput.ReadToEndAsync());
                        if (await Task.WhenAny(done, Task.Delay(TimeSpan.FromSeconds(12), token)).ConfigureAwait(false) != done)
                        {
                            token.ThrowIfCancellationRequested();
                            throw new IOException("PDF 裁片渲染超时。");
                        }
                        token.ThrowIfCancellationRequested();
                        string[] streams = await done.ConfigureAwait(false);
                        process.WaitForExit(1000);
                        if (!process.HasExited || process.ExitCode != 0 || !File.Exists(png))
                        {
                            string stderr = (streams[0] ?? "").Trim();
                            if (!string.IsNullOrWhiteSpace(stderr))
                                LogHelper.Warn("PitStop 裁片工具 stderr：" + stderr);
                            throw new IOException("PDF 裁片渲染失败，请确认文件未损坏或未加密。");
                        }
                        using (var rendered = new Bitmap(png))
                            return new Bitmap(rendered);
                    }
                    finally
                    {
                        if (!process.HasExited)
                        {
                            try { process.Kill(); }
                            catch (InvalidOperationException) { }
                            catch (Win32Exception) { }
                            process.WaitForExit(500);
                        }
                    }
                }
            }
            finally
            {
                try { File.Delete(png); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static Rectangle PixelArea(SizeF size, RectangleF area, int dpi)
        {
            if (area.Width <= 0 || area.Height <= 0 || area.Left < 0 || area.Top < 0 ||
                area.Left >= 1f || area.Top >= 1f ||
                area.Right > 1.0001f || area.Bottom > 1.0001f || size.Width <= 0 || size.Height <= 0)
                throw new ArgumentException("请选择有效的 PDF 裁片范围。");

            double width = size.Width * dpi / 72d;
            double height = size.Height * dpi / 72d;
            int left = checked((int)Math.Floor(Math.Min(area.Left, 1f) * width));
            int top = checked((int)Math.Floor(Math.Min(area.Top, 1f) * height));
            int right = checked((int)Math.Ceiling(Math.Min(area.Right, 1f) * width));
            int bottom = checked((int)Math.Ceiling(Math.Min(area.Bottom, 1f) * height));
            if (right <= left || bottom <= top)
                throw new ArgumentException("请选择有效的 PDF 裁片范围。");
            if ((long)(right - left) * (bottom - top) > 24000000)
                throw new IOException("裁片过大，请缩小到需要复核的文字区域。");
            return Rectangle.FromLTRB(left, top, right, bottom);
        }
    }
}
