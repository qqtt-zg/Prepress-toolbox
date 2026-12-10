using System;
using System.Collections.Generic;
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

    internal enum AcrobatLinkedDocState
    {
        Active,
        /// <summary>Acrobat 当前前台已切到其他标签页，但原已读文档仍在后台标签页保持打开。</summary>
        BackgroundTab,
        Closed,
        SwitchedOrSavedAs
    }

    internal enum ExternalDocumentBridgeState
    {
        Unavailable,
        NoAcrobatProcess,
        OpenActive,
        OtherDocActive,
        NoActiveDoc
    }

    internal readonly struct ExternalDocumentBridgeCheck
    {
        public ExternalDocumentBridgeCheck(ExternalDocumentBridgeState state, string activeFilePath = null)
        {
            State = state;
            ActiveFilePath = activeFilePath;
        }

        public ExternalDocumentBridgeState State { get; }
        public string ActiveFilePath { get; }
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

            return Task.Run(() => RequestAsync(foreground.Value, () => _readForeground() == foreground,
                cancellationToken), cancellationToken);
        }

        internal Task<AcrobatActiveDocState> RequestForEditorAsync(AcrobatActiveDocState linked, IntPtr editor,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var foreground = _readForeground();
            if (!foreground.HasValue || foreground.Value.Window != editor.ToInt64() ||
                !MatchesProcess(linked, foreground.Value.Pid, foreground.Value.Started) ||
                !TryGetWindowHandle(linked, out long documentWindow))
                return Task.FromResult<AcrobatActiveDocState>(null);

            // 前台可为 Qt 编辑器，但请求仍必须由 Acrobat SDK 对实际活动文档的主窗口应答。
            var document = (foreground.Value.Pid, documentWindow, foreground.Value.Started);
            return Task.Run(() => RequestAsync(document, () => _readForeground() == foreground,
                cancellationToken), cancellationToken);
        }

        private async Task<AcrobatActiveDocState> RequestAsync((int Pid, long Window, DateTime Started) foreground,
            Func<bool> isStillForeground, CancellationToken cancellationToken)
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
                    if (!isStillForeground())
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

        internal static bool MatchesWindow(AcrobatActiveDocState state, long window) =>
            TryGetWindowHandle(state, out long actual) && actual == window;

        private static bool TryGetWindowHandle(AcrobatActiveDocState state, out long actual)
        {
            actual = 0;
            string handle = state?.WindowHandle;
            return handle != null && handle.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                long.TryParse(handle.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out actual) &&
                actual != 0;
        }

        internal static bool MatchesLinkedDocument(AcrobatActiveDocState source, AcrobatActiveDocState observed,
            bool requireSamePage) =>
            source != null && observed?.HasActiveDoc == true &&
            MatchesProcess(observed, source.AcrobatPid, source.ProcessStartUtc.ToUniversalTime()) &&
            observed.SessionId == source.SessionId &&
            TryGetWindowHandle(source, out long sourceWindow) && MatchesWindow(observed, sourceWindow) &&
            IsFullPdfPath(source.NormalizedFilePath) &&
            string.Equals(source.NormalizedFilePath, observed.NormalizedFilePath, StringComparison.OrdinalIgnoreCase) &&
            (!requireSamePage || (observed.PageNumber == source.PageNumber && observed.TotalPages == source.TotalPages));

        internal bool IsEditorContextCurrent(AcrobatActiveDocState verified, IntPtr editor, bool requireSamePage)
        {
            var foreground = _readForeground();
            if (!foreground.HasValue || foreground.Value.Window != editor.ToInt64() ||
                !MatchesProcess(verified, foreground.Value.Pid, foreground.Value.Started))
                return false;

            var snapshot = ReadSessionSnapshot(verified);
            return snapshot != null && (snapshot.Seq < verified.Seq ||
                MatchesLinkedDocument(verified, snapshot, requireSamePage));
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
            else if (trimmed.Length > 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':')
                trimmed = trimmed.Replace('/', '\\');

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

        internal static bool MatchesProcess(AcrobatActiveDocState state, int pid, DateTime started)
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

        internal static (int Pid, long Window, DateTime Started)? ReadForeground()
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

        internal IntPtr[] CaptureDocumentViewHandles(int pid, string pdfPath)
        {
            if (pid <= 0 || string.IsNullOrWhiteSpace(pdfPath))
                return Array.Empty<IntPtr>();

            string fileName = Path.GetFileName(pdfPath);
            if (string.IsNullOrWhiteSpace(fileName))
                return Array.Empty<IntPtr>();

            var matches = new List<IntPtr>();
            EnumWindows((window, _) =>
            {
                if (GetWindowThreadProcessId(window, out int windowPid) == 0 || windowPid != pid)
                    return true;
                if (IsDocumentView(window, pid, fileName))
                    matches.Add(window);
                if (GetWindowClass(window) == "AcrobatSDIWindow")
                {
                    EnumChildWindows(window, (child, __) =>
                    {
                        if (IsDocumentView(child, pid, fileName))
                            matches.Add(child);
                        return true;
                    }, IntPtr.Zero);
                }
                return true;
            }, IntPtr.Zero);
            // 同名不同路径的两个视图无法通过标题区分，不能把其中任何一个当作关闭凭据。
            return matches.Count == 1 ? matches.ToArray() : Array.Empty<IntPtr>();
        }

        internal AcrobatLinkedDocState CheckLinkedDocumentState(
            AcrobatActiveDocState linked,
            IntPtr[] trackedViews,
            Func<string, bool?> isDocumentOpenInAcrobat = null)
        {
            if (linked == null)
                return AcrobatLinkedDocState.Active;

            if (!IsAcrobatProcessAlive(linked))
                return AcrobatLinkedDocState.Closed;

            // 先核对插件最新会话快照：未关闭原稿但切到/新打开另一份 PDF，或原生另存到其他路径时，
            // 快照路径会立即变为新路径；若所有文档均关闭，HasActiveDoc 会变为 false。
            var snapshot = ReadSessionSnapshot(linked);
            if (snapshot != null && snapshot.Seq >= linked.Seq)
            {
                if (!snapshot.HasActiveDoc)
                    return AcrobatLinkedDocState.Closed;

                if (IsFullPdfPath(linked.NormalizedFilePath) &&
                    (!IsFullPdfPath(snapshot.NormalizedFilePath) ||
                     !string.Equals(snapshot.NormalizedFilePath, linked.NormalizedFilePath, StringComparison.OrdinalIgnoreCase)))
                {
                    // 若原文档仍在 Acrobat 后台标签页打开，仅进入「切走暂挂」防串稿，不误清空已读信息
                    bool? stillOpen = isDocumentOpenInAcrobat?.Invoke(linked.NormalizedFilePath);
                    if (stillOpen == true)
                        return AcrobatLinkedDocState.BackgroundTab;

                    if (!stillOpen.HasValue && trackedViews != null && trackedViews.Length > 0)
                    {
                        string linkedName = Path.GetFileName(linked.NormalizedFilePath);
                        string activeName = string.IsNullOrWhiteSpace(snapshot.NormalizedFilePath)
                            ? null
                            : Path.GetFileName(snapshot.NormalizedFilePath);
                        bool sameFileName = !string.IsNullOrEmpty(linkedName) &&
                            string.Equals(linkedName, activeName, StringComparison.OrdinalIgnoreCase);
                        if (!sameFileName && trackedViews.Any(handle => IsDocumentView(handle, linked.AcrobatPid, linkedName)))
                            return AcrobatLinkedDocState.BackgroundTab;
                    }

                    return AcrobatLinkedDocState.SwitchedOrSavedAs;
                }
            }

            if (trackedViews != null && trackedViews.Length > 0)
            {
                string fileName = Path.GetFileName(linked.NormalizedFilePath);
                if (!trackedViews.Any(handle => IsDocumentView(handle, linked.AcrobatPid, fileName)))
                    return AcrobatLinkedDocState.Closed;
            }

            return AcrobatLinkedDocState.Active;
        }

        internal bool IsLinkedDocumentClosed(AcrobatActiveDocState linked, IntPtr[] trackedViews) =>
            CheckLinkedDocumentState(linked, trackedViews) != AcrobatLinkedDocState.Active;

        /// <summary>
        /// 免 COM 查询指定 PDF（如标色工作副本）在当前运行中的 Adobe Acrobat 里的实时打开状态：
        /// 直接读取 MyAcroPlugin.api 写入的会话快照，毫秒级返回且绝不因 Acrobat 模态弹窗而阻塞卡死。
        /// </summary>
        internal ExternalDocumentBridgeCheck CheckExternalDocumentState(string targetPath)
        {
            string normalizedTarget = NormalizePdfPath(targetPath);
            var liveProcesses = GetRunningAcrobatProcesses();
            if (liveProcesses.Count == 0)
                return new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.NoAcrobatProcess);

            if (string.IsNullOrEmpty(_directory) || !Directory.Exists(_directory))
                return new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.Unavailable);

            bool foundAnySnapshot = false;
            string otherActivePath = null;

            foreach (var proc in liveProcesses)
            {
                AcrobatActiveDocState latest = null;
                try
                {
                    foreach (string file in Directory.EnumerateFiles(_directory, $"acrobat_active_doc.{proc.Pid}.*.json"))
                    {
                        var state = TryRead(file);
                        if (state == null || state.AcrobatPid != proc.Pid)
                            continue;
                        if (proc.StartUtc.HasValue && !MatchesProcess(state, proc.Pid, proc.StartUtc.Value))
                            continue;
                        if (latest == null || state.Seq > latest.Seq)
                            latest = state;
                    }
                }
                catch { }

                if (latest == null)
                    continue;

                foundAnySnapshot = true;
                if (latest.HasActiveDoc)
                {
                    string activePath = latest.NormalizedFilePath;
                    if (!string.IsNullOrEmpty(normalizedTarget) &&
                        !string.IsNullOrEmpty(activePath) &&
                        string.Equals(activePath, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        return new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OpenActive, activePath);
                    }

                    otherActivePath ??= activePath;
                }
            }

            if (!foundAnySnapshot)
                return new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.Unavailable);

            return otherActivePath != null
                ? new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.OtherDocActive, otherActivePath)
                : new ExternalDocumentBridgeCheck(ExternalDocumentBridgeState.NoActiveDoc);
        }

        /// <summary>
        /// 纯 Win32 轻量检查所有运行中的 Acrobat 进程中是否存在指定 PDF 文件名对应的文档视图窗口（AVL_AVView）。
        /// </summary>
        internal bool HasAnyAcrobatDocumentView(string pdfPath)
        {
            if (string.IsNullOrWhiteSpace(pdfPath))
                return false;
            string fileName = Path.GetFileName(pdfPath);
            if (string.IsNullOrWhiteSpace(fileName))
                return false;

            var livePids = new HashSet<int>(GetRunningAcrobatProcesses().Select(p => p.Pid));
            if (livePids.Count == 0)
                return false;

            bool found = false;
            EnumWindows((window, _) =>
            {
                if (found)
                    return false;
                if (GetWindowThreadProcessId(window, out int windowPid) == 0 || !livePids.Contains(windowPid))
                    return true;
                if (IsDocumentView(window, windowPid, fileName))
                {
                    found = true;
                    return false;
                }
                if (GetWindowClass(window) == "AcrobatSDIWindow")
                {
                    EnumChildWindows(window, (child, __) =>
                    {
                        if (IsDocumentView(child, windowPid, fileName))
                        {
                            found = true;
                            return false;
                        }
                        return true;
                    }, IntPtr.Zero);
                }
                return !found;
            }, IntPtr.Zero);
            return found;
        }

        private static List<(int Pid, DateTime? StartUtc)> GetRunningAcrobatProcesses()
        {
            var result = new List<(int Pid, DateTime? StartUtc)>();
            foreach (string processName in new[] { "Acrobat", "AcroRd32" })
            {
                Process[] processes = null;
                try
                {
                    processes = Process.GetProcessesByName(processName);
                    foreach (var process in processes)
                    {
                        try
                        {
                            if (process.HasExited)
                                continue;
                            DateTime? startUtc = null;
                            try { startUtc = process.StartTime.ToUniversalTime(); }
                            catch (System.ComponentModel.Win32Exception) { }
                            result.Add((process.Id, startUtc));
                        }
                        catch { }
                    }
                }
                catch { }
                finally
                {
                    if (processes != null)
                    {
                        foreach (var proc in processes)
                        {
                            try { proc.Dispose(); } catch { }
                        }
                    }
                }
            }
            return result;
        }

        private static bool IsDocumentView(IntPtr window, int pid, string fileName) =>
            window != IntPtr.Zero && IsWindow(window) &&
            GetWindowThreadProcessId(window, out int windowPid) != 0 && windowPid == pid &&
            string.Equals(GetWindowClass(window), "AVL_AVView", StringComparison.Ordinal) &&
            string.Equals(GetWindowTitle(window), fileName, StringComparison.OrdinalIgnoreCase);

        private AcrobatActiveDocState ReadSessionSnapshot(AcrobatActiveDocState linked)
        {
            if (linked == null || string.IsNullOrEmpty(_directory))
                return null;
            string snapshotPath = Path.Combine(_directory, $"acrobat_active_doc.{linked.AcrobatPid}.{linked.SessionId:D}.json");
            if (!File.Exists(snapshotPath))
                return null;
            var state = TryRead(snapshotPath);
            if (!MatchesProcess(state, linked.AcrobatPid, linked.ProcessStartUtc.ToUniversalTime()) ||
                state.SessionId != linked.SessionId)
                return null;
            return state;
        }

        private static bool IsAcrobatProcessAlive(AcrobatActiveDocState linked)
        {
            try
            {
                using (var process = Process.GetProcessById(linked.AcrobatPid))
                {
                    if (process.HasExited)
                        return false;
                    return MatchesProcess(linked, linked.AcrobatPid, process.StartTime.ToUniversalTime());
                }
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return true; }
        }

        private static string GetWindowClass(IntPtr handle)
        {
            var buffer = new StringBuilder(128);
            GetClassName(handle, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        private static string GetWindowTitle(IntPtr handle)
        {
            var buffer = new StringBuilder(260);
            GetWindowText(handle, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        private delegate bool EnumWindowCallback(IntPtr window, IntPtr data);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumWindowCallback callback, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
    }
}
