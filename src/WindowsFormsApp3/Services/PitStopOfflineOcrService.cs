using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WindowsFormsApp3.Services
{
    internal static class PitStopOfflineOcrService
    {
        private static string Executable => Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "ocr", "PitStopOcrWorker", "PitStopOcrWorker.exe");

        public static bool IsInstalled => File.Exists(Executable);

        public static async Task<IReadOnlyList<string>> ReadAsync(Bitmap bitmap, bool singleLine, CancellationToken token)
        {
            if (!IsInstalled)
                throw new FileNotFoundException("未安装 PitStop 离线 OCR 组件。");

            string image = Path.Combine(Path.GetTempPath(), $"PitStop-OCR-{Guid.NewGuid():N}.png");
            string requestNonce = Guid.NewGuid().ToString("D");
            try
            {
                await Task.Run(() => bitmap.Save(image, ImageFormat.Png), token).ConfigureAwait(false);
                using (var worker = Process.Start(new ProcessStartInfo
                {
                    FileName = Executable,
                    WorkingDirectory = Path.GetDirectoryName(Executable),
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                }))
                {
                    if (worker == null)
                        throw new IOException("无法启动离线 OCR。");

                    try
                    {
                        var output = worker.StandardOutput.ReadToEndAsync();
                        var errorOutput = worker.StandardError.ReadToEndAsync();
                        var request = JsonConvert.SerializeObject(new { requestNonce, imagePath = image, singleLine },
                            new JsonSerializerSettings { StringEscapeHandling = StringEscapeHandling.EscapeNonAscii });
                        await worker.StandardInput.WriteLineAsync(request).ConfigureAwait(false);
                        worker.StandardInput.Close();

                        var result = Task.WhenAll(output, errorOutput);
                        if (await Task.WhenAny(result, Task.Delay(TimeSpan.FromSeconds(12), token)).ConfigureAwait(false) != result)
                        {
                            token.ThrowIfCancellationRequested();
                            throw new IOException("离线 OCR 识别超时，请尝试缩小区域。");
                        }
                        token.ThrowIfCancellationRequested();

                        var reply = JObject.Parse((await result.ConfigureAwait(false))[0]);
                        if ((string)reply["requestNonce"] != requestNonce || !(reply["lines"] is JArray lines))
                            throw new IOException((string)reply["error"] ?? "离线 OCR 未返回本次识别结果。");

                        var values = new List<string>();
                        foreach (var line in lines)
                        {
                            string text = (string)line["text"];
                            if (!string.IsNullOrWhiteSpace(text))
                                values.Add(text);
                        }
                        return values;
                    }
                    finally
                    {
                        if (!worker.HasExited)
                        {
                            try { worker.Kill(); }
                            catch (InvalidOperationException) { }
                            worker.WaitForExit(1000);
                        }
                    }
                }
            }
            finally
            {
                try { File.Delete(image); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
