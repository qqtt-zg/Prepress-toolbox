using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace WindowsFormsApp3.Services
{
    internal sealed class AcrobatActiveDocState
    {
        public int SchemaVersion { get; set; }
        public int AcrobatPid { get; set; }
        public DateTime ProcessStartUtc { get; set; }
        public Guid SessionId { get; set; }
        public string WindowHandle { get; set; }
        public Guid? RequestNonce { get; set; }
        public long Seq { get; set; }
        public bool HasActiveDoc { get; set; }
        public bool? NeedsSave { get; set; }
        public int PageNumber { get; set; }
        public int TotalPages { get; set; }
        public string FilePath { get; set; }

        public string NormalizedFilePath => AcrobatActiveFileResolver.NormalizePdfPath(FilePath);

        public bool CanReadSavedPage => HasActiveDoc && NeedsSave == false && PageNumber > 0 &&
            PageNumber <= TotalPages && AcrobatActiveFileResolver.IsFullPdfPath(NormalizedFilePath);
    }

    internal sealed class AcrobatActiveFileResolver
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver()
        };
        private readonly string _directory;
        private readonly Func<(int Pid, long Window, DateTime Started)?> _readForeground;

        public AcrobatActiveFileResolver() : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrepressToolbox"))
        {
        }

        internal AcrobatActiveFileResolver(string directory,
            Func<(int Pid, long Window, DateTime Started)?> readForeground = null)
        {
            _directory = directory;
            _readForeground = readForeground ?? ReadForeground;
        }

        public Task<AcrobatActiveDocState> RequestAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var foreground = _readForeground();
            if (foreground == null)
                return Task.FromResult<AcrobatActiveDocState>(null);

            return Task.Run(() => RequestAsync(foreground.Value, cancellationToken), cancellationToken);
        }

        private async Task<AcrobatActiveDocState> RequestAsync((int Pid, long Window, DateTime Started) foreground,
            CancellationToken cancellationToken)
        {
            if (!Directory.Exists(_directory))
                return null;

            var sessions = Directory.EnumerateFiles(_directory, $"acrobat_active_doc.{foreground.Pid}.*.json")
                .Select(TryRead).Where(state => MatchesProcess(state, foreground.Pid, foreground.Started))
                .Select(state => state.SessionId).Distinct().Take(2).ToArray();
            if (sessions.Length != 1)
                return null;

            Guid session = sessions[0];
            Guid nonce = Guid.NewGuid();
            string identity = $"{foreground.Pid}.{session:D}.{nonce:D}";
            string request = Path.Combine(_directory, $"acrobat_request.{identity}.json");
            string reply = Path.Combine(_directory, $"acrobat_reply.{identity}.json");
            string temporary = request + ".tmp";

            try
            {
                // 只发布当前前台窗口的一次性请求。通知快照只用于发现插件会话。
                var payload = new
                {
                    SchemaVersion = 1,
                    AcrobatPid = foreground.Pid,
                    SessionId = session,
                    RequestNonce = nonce,
                    WindowHandle = "0x" + foreground.Window.ToString("X", CultureInfo.InvariantCulture)
                };
                File.WriteAllText(temporary, JsonConvert.SerializeObject(payload, JsonSettings), Utf8);
                File.Move(temporary, request);

                var elapsed = Stopwatch.StartNew();
                while (elapsed.ElapsedMilliseconds < 1500)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_readForeground() != foreground)
                        return null;

                    var state = TryRead(reply);
                    if (IsCurrentReply(state, foreground.Pid, foreground.Window, foreground.Started, session, nonce))
                        return state;

                    await Task.Delay(20, cancellationToken).ConfigureAwait(false);
                }
                return null;
            }
            finally
            {
                TryDelete(temporary);
                TryDelete(request);
                TryDelete(reply);
            }
        }

        internal static bool IsCurrentReply(AcrobatActiveDocState state, int pid, long window, DateTime started,
            Guid session, Guid nonce)
        {
            if (!MatchesProcess(state, pid, started) || state.SessionId != session || state.RequestNonce != nonce)
                return false;
            return MatchesWindow(state, window);
        }

        internal bool IsStillForeground(AcrobatActiveDocState sampled)
        {
            var current = _readForeground();
            return current.HasValue && MatchesProcess(sampled, current.Value.Pid, current.Value.Started) &&
                MatchesWindow(sampled, current.Value.Window);
        }

        private static bool MatchesWindow(AcrobatActiveDocState state, long window)
        {
            string handle = state.WindowHandle;
            return handle != null && handle.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                long.TryParse(handle.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long actual) &&
                actual == window;
        }

        internal static string NormalizePdfPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return path;

            string trimmed = path.Trim();
            if (trimmed.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                trimmed = @"\\" + trimmed.Substring(8);
            else if (trimmed.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase) &&
                trimmed.Length > 6 && char.IsLetter(trimmed[4]) && trimmed[5] == ':')
                trimmed = trimmed.Substring(4);
            else if (trimmed.StartsWith("//", StringComparison.Ordinal))
                trimmed = @"\\" + trimmed.Substring(2).Replace('/', '\\');

            return trimmed;
        }

        internal static bool IsFullPdfPath(string path)
        {
            string normalized = NormalizePdfPath(path);
            if (string.IsNullOrWhiteSpace(normalized) || !normalized.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                return false;
            return normalized.StartsWith(@"\\", StringComparison.Ordinal) ||
                (normalized.Length > 3 && char.IsLetter(normalized[0]) && normalized[1] == ':' &&
                    (normalized[2] == '\\' || normalized[2] == '/'));
        }

        private static bool MatchesProcess(AcrobatActiveDocState state, int pid, DateTime started)
        {
            // 插件使用 Windows FILETIME 转到毫秒 UTC，比较时采用同样的精度。
            return state != null && state.SchemaVersion == 1 && state.Seq > 0 &&
                state.SessionId != Guid.Empty && state.AcrobatPid == pid &&
                state.ProcessStartUtc.ToUniversalTime().Ticks / TimeSpan.TicksPerMillisecond ==
                started.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static AcrobatActiveDocState TryRead(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length == 0 || stream.Length > 32768)
                        return null;
                    using (var reader = new StreamReader(stream, Utf8, false))
                        return JsonConvert.DeserializeObject<AcrobatActiveDocState>(reader.ReadToEnd(), JsonSettings);
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (DecoderFallbackException) { return null; }
            catch (JsonException) { return null; }
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static (int Pid, long Window, DateTime Started)? ReadForeground()
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero)
                return null;
            GetWindowThreadProcessId(window, out int pid);
            if (pid <= 0)
                return null;

            try
            {
                using (var process = Process.GetProcessById(pid))
                {
                    string name = process.ProcessName;
                    if (!string.Equals(name, "Acrobat", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(name, "AcroRd32", StringComparison.OrdinalIgnoreCase))
                        return null;

                    return (pid, window.ToInt64(), process.StartTime.ToUniversalTime());
                }
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    }
}
