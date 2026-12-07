using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WindowsFormsApp3.Utils;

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

                        string[] streams = await result.ConfigureAwait(false);
                        string stdout = streams[0] ?? "";
                        string stderr = streams[1] ?? "";
                        worker.WaitForExit(1000);

                        if (!string.IsNullOrWhiteSpace(stderr))
                            LogHelper.Warn("PitStop 离线 OCR 进程 stderr：" + stderr.Trim());

                        if (worker.HasExited && worker.ExitCode != 0 && string.IsNullOrWhiteSpace(stdout))
                            throw new IOException($"离线 OCR 异常退出（退出码 {worker.ExitCode}），请检查本地 OCR 组件。");

                        if (string.IsNullOrWhiteSpace(stdout))
                            throw new IOException("离线 OCR 未返回识别结果，请重试。");

                        JObject reply;
                        try
                        {
                            // 若底层推理库仍向 stdout 输出了杂项日志，优先取最后一行 JSON 载荷解析。
                            string jsonLine = ExtractLastJsonLine(stdout);
                            reply = JObject.Parse(jsonLine);
                        }
                        catch (JsonException ex)
                        {
                            LogHelper.Warn($"PitStop 离线 OCR 输出解析失败：{ex.Message}；stdout={stdout.Trim()}");
                            throw new IOException("离线 OCR 返回格式异常，请检查本地 OCR 组件或重试。");
                        }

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
                            catch (Win32Exception) { }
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

        internal static string ExtractLastJsonLine(string stdout)
        {
            if (string.IsNullOrWhiteSpace(stdout))
                return "";
            string[] lines = stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string candidate = lines[i].Trim();
                if (candidate.StartsWith("{", StringComparison.Ordinal) && candidate.EndsWith("}", StringComparison.Ordinal))
                    return candidate;
            }
            return stdout.Trim();
        }
    }
}
