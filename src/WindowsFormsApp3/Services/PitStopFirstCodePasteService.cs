using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Services
{
    internal enum PitStopPasteResult
    {
        Pasted,
        NoEditor,
        TargetChanged,
        SelectionUnavailable,
        Unverified,
        AccessDenied
    }

    internal static class PitStopFirstCodePasteService
    {
        private const uint GetText = 0x000D;
        private const uint GetSelection = 0x00B0;
        private const uint ReplaceSelection = 0x00C2;
        private const uint GetTextLimit = 0x00D5;
        private const int StyleIndex = -16;
        private const int EditPassword = 0x0020;
        private const int EditReadOnly = 0x0800;
        private const uint RootOwner = 3;
        private const uint MovingOrMenuOpen = 0x001E;
        private const uint MessageFlags = 0x0022;
        private const uint MessageTimeoutMs = 200;
        private const int MaximumEditorLength = 8192;
        private const uint InputKeyboard = 1;
        private const uint KeyEventKeyUp = 0x0002;
        private const uint KeyEventUnicode = 0x0004;
        private const int ErrorAccessDenied = 5;

        internal static (IntPtr Foreground, IntPtr Focus) CaptureFocus()
        {
            IntPtr foreground = GetForegroundWindow();
            uint thread = GetWindowThreadProcessId(foreground, out _);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
            return thread != 0 && GetGUIThreadInfo(thread, ref info) && info.Focus != IntPtr.Zero &&
                (info.Flags & MovingOrMenuOpen) == 0
                ? (foreground, info.Focus) : default;
        }

        internal static PitStopPasteResult Paste(string code, (IntPtr Foreground, IntPtr Focus) target,
            AcrobatActiveDocState source, Func<bool> verifyEditor, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var acrobat = AcrobatActiveFileResolver.ReadForeground();
            if (target.Focus == IntPtr.Zero || !acrobat.HasValue ||
                acrobat.Value.Window != target.Foreground.ToInt64())
            {
                LogPasteDiagnostic(PitStopPasteResult.NoEditor, target, null, "foreground_not_acrobat");
                return PitStopPasteResult.NoEditor;
            }

            IntPtr owner = GetAncestor(target.Foreground, RootOwner);
            bool enfocusWindow = IsEnfocusWindow(target.Foreground);
            bool knownEditorWindow = HasEditorCaption(WindowTitle(target.Foreground)) ||
                HasEditorCaption(WindowTitle(owner));
            bool IsCurrent() => MatchesSourceContext(source, acrobat.Value, verifyEditor) && CaptureFocus() == target;
            if (GetWindowThreadProcessId(target.Focus, out int pid) == 0 || pid != acrobat.Value.Pid || !IsCurrent())
            {
                LogPasteDiagnostic(PitStopPasteResult.TargetChanged, target, null, "source_context_mismatch");
                return PitStopPasteResult.TargetChanged;
            }

            bool nativeEditor = IsNativeEdit(target.Focus);
            if (knownEditorWindow && nativeEditor)
                return PasteNativeSelection(code, target.Focus, IsCurrent, token);

            // 窗口内绘制的编辑框没有独立 HWND，通过 UI Automation 定位具体控件及选区。
            AutomationElement element = null;
            try
            {
                element = AutomationElement.FocusedElement;
            }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }

            bool isEditableUiaElement = false;
            if (element != null)
            {
                try
                {
                    var current = element.Current;
                    bool isTextControl = current.ControlType == ControlType.Edit ||
                        current.ControlType == ControlType.Document;
                    isEditableUiaElement = current.ProcessId == pid && isTextControl &&
                        current.IsEnabled && current.HasKeyboardFocus && !current.IsPassword && !current.IsOffscreen &&
                        (enfocusWindow || knownEditorWindow || HasEditorAncestor(element, pid));
                }
                catch (ElementNotAvailableException) { isEditableUiaElement = false; }
                catch (COMException) { isEditableUiaElement = false; }
            }

            if (!isEditableUiaElement)
            {
                LogPasteDiagnostic(PitStopPasteResult.NoEditor, target, element, "not_editable_pitstop_control");
                return PitStopPasteResult.NoEditor;
            }

            if (nativeEditor && TryGetNativeHandle(element) == target.Focus.ToInt64())
                return PasteNativeSelection(code, target.Focus, IsCurrent, token);

            ValuePattern valuePattern = null;
            try
            {
                if (element.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern))
                {
                    valuePattern = (ValuePattern)pattern;
                    if (valuePattern.Current.IsReadOnly)
                    {
                        LogPasteDiagnostic(PitStopPasteResult.SelectionUnavailable, target, element, "value_pattern_readonly");
                        return PitStopPasteResult.SelectionUnavailable;
                    }

                    string currentValue = valuePattern.Current.Value;
                    if (TryReadSelection(element, currentValue, out var selection))
                    {
                        string replacement = ReplaceSelectedText(selection.Text, selection.Start, selection.End, code);
                        token.ThrowIfCancellationRequested();
                        if (!TryReadSelection(element, valuePattern.Current.Value, out var latest) || latest != selection ||
                            !IsStillFocusedElement(element) || !IsCurrent())
                        {
                            LogPasteDiagnostic(PitStopPasteResult.TargetChanged, target, element, "selection_changed_before_setvalue");
                            return PitStopPasteResult.TargetChanged;
                        }

                        // 优先用 UIA SetValue 精准替换选区，保留前后文字且不触碰剪贴板。
                        token.ThrowIfCancellationRequested();
                        valuePattern.SetValue(replacement);
                        return valuePattern.Current.Value == replacement
                            ? PitStopPasteResult.Pasted : PitStopPasteResult.Unverified;
                    }
                }
            }
            catch (ElementNotAvailableException)
            {
                return PitStopPasteResult.TargetChanged;
            }
            catch (COMException error) when (error.ErrorCode == unchecked((int)0x80070005))
            {
                return PitStopPasteResult.AccessDenied;
            }
            catch (COMException)
            {
                // Qt 编辑器部分属性读取失败时，继续回退到 Unicode 键入路径。
            }
            catch (InvalidOperationException) { }
            catch (NotSupportedException) { }

            // 只有尚未尝试写入的已识别编辑框才进入兼容路径。
            return PasteViaUnicodeInput(code, target, element, valuePattern, IsCurrent, token);
        }

        internal static bool MatchesSourceContext(AcrobatActiveDocState source,
            (int Pid, long Window, DateTime Started) acrobat, Func<bool> verifyEditor) =>
            source == null ||
            (AcrobatActiveFileResolver.MatchesProcess(source, acrobat.Pid, acrobat.Started) &&
                verifyEditor?.Invoke() == true);

        private static PitStopPasteResult PasteViaUnicodeInput(string code, (IntPtr Foreground, IntPtr Focus) target,
            AutomationElement element, ValuePattern valuePattern, Func<bool> isCurrent, CancellationToken token)
        {
            string beforeValue = ReadUiaText(element, valuePattern);

            var inputs = new Input[code.Length * 2];
            int idx = 0;
            foreach (char ch in code)
            {
                inputs[idx++] = new Input
                {
                    Type = InputKeyboard,
                    Union = new InputUnion
                    {
                        Keyboard = new KeyboardInput { Scan = ch, Flags = KeyEventUnicode }
                    }
                };
                inputs[idx++] = new Input
                {
                    Type = InputKeyboard,
                    Union = new InputUnion
                    {
                        Keyboard = new KeyboardInput { Scan = ch, Flags = KeyEventUnicode | KeyEventKeyUp }
                    }
                };
            }

            token.ThrowIfCancellationRequested();
            if (!IsStillFocusedElement(element) || !isCurrent())
            {
                LogPasteDiagnostic(PitStopPasteResult.TargetChanged, target, element, "focus_changed_before_sendinput");
                return PitStopPasteResult.TargetChanged;
            }
            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
            if (sent == 0)
            {
                int err = Marshal.GetLastWin32Error();
                var res = err == ErrorAccessDenied ? PitStopPasteResult.AccessDenied : PitStopPasteResult.Unverified;
                LogPasteDiagnostic(res, target, element, $"sendinput_zero_err_{err}");
                return res;
            }
            if (sent != inputs.Length)
            {
                LogPasteDiagnostic(PitStopPasteResult.Unverified, target, element, $"sendinput_partial_{sent}_of_{inputs.Length}");
                return PitStopPasteResult.Unverified;
            }

            // Qt 控件消费长串模拟键入可能需要超过 60ms，改为短间隔轮询验收，避免误报失败引发操作员二次重复粘贴。
            if (beforeValue != null)
            {
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    Thread.Sleep(35);
                    token.ThrowIfCancellationRequested();
                    string afterValue = ReadUiaText(element, valuePattern);
                    if (HasVerifiedUnicodeInsertion(beforeValue, afterValue, code))
                        return PitStopPasteResult.Pasted;
                }

                LogPasteDiagnostic(PitStopPasteResult.Unverified, target, element, "sendinput_value_not_verified");
                return PitStopPasteResult.Unverified;
            }

            return PitStopPasteResult.Unverified;
        }

        internal static bool HasVerifiedUnicodeInsertion(string before, string after, string code)
        {
            if (before == null || after == null || string.IsNullOrEmpty(code) ||
                string.Equals(before, after, StringComparison.Ordinal))
                return false;

            return string.Equals(after, code, StringComparison.Ordinal) ||
                CountOccurrences(after, code) > CountOccurrences(before, code);
        }

        private static int CountOccurrences(string text, string code)
        {
            int count = 0;
            for (int start = 0; (start = text.IndexOf(code, start, StringComparison.Ordinal)) >= 0;
                start += code.Length)
                count++;
            return count;
        }

        private static bool IsStillFocusedElement(AutomationElement element)
        {
            try
            {
                return element.Equals(AutomationElement.FocusedElement);
            }
            catch (ElementNotAvailableException) { return false; }
            catch (COMException) { return false; }
        }

        private static long TryGetNativeHandle(AutomationElement element)
        {
            try { return element.Current.NativeWindowHandle; }
            catch (ElementNotAvailableException) { return 0; }
            catch (COMException) { return 0; }
        }

        private static void LogPasteDiagnostic(PitStopPasteResult result, (IntPtr Foreground, IntPtr Focus) target,
            AutomationElement element, string reason)
        {
            try
            {
                string fgCls = target.Foreground != IntPtr.Zero ? WindowClass(target.Foreground) : "";
                string fgTitle = target.Foreground != IntPtr.Zero ? WindowTitle(target.Foreground) : "";
                string focusCls = target.Focus != IntPtr.Zero ? WindowClass(target.Focus) : "";
                string elType = "";
                string elCls = "";
                if (element != null)
                {
                    try
                    {
                        elType = element.Current.ControlType?.ProgrammaticName ?? "";
                        elCls = element.Current.ClassName ?? "";
                    }
                    catch { }
                }
                LogHelper.Warn(
                    $"PitStop 粘贴首码未执行: result={result}, reason={reason}, fgCls={fgCls}, fgTitle={fgTitle}, focusCls={focusCls}, elType={elType}, elCls={elCls}");
            }
            catch { }
        }

        internal static PitStopPasteResult PasteNativeSelection(string code, IntPtr handle,
            Func<bool> isStillFocused, CancellationToken token)
        {
            if (!TryReadNativeSelection(handle, out var selection))
                return PitStopPasteResult.SelectionUnavailable;
            string replacement = ReplaceSelectedText(selection.Text, selection.Start, selection.End, code);
            if (SendMessageTimeout(handle, GetTextLimit, IntPtr.Zero, IntPtr.Zero,
                MessageFlags, MessageTimeoutMs, out UIntPtr limit) == IntPtr.Zero ||
                (ulong)replacement.Length > limit.ToUInt64())
                return PitStopPasteResult.SelectionUnavailable;

            token.ThrowIfCancellationRequested();
            if (!TryReadNativeSelection(handle, out var latest) || latest != selection || !isStillFocused())
                return PitStopPasteResult.TargetChanged;

            // 定向替换选区，保留原来的前后文字、撤销能力和剪贴板内容。
            token.ThrowIfCancellationRequested();
            return SendTextMessage(handle, ReplaceSelection, new IntPtr(1), code,
                MessageFlags, MessageTimeoutMs, out _) != IntPtr.Zero &&
                TryReadNativeText(handle, out string observed) && observed == replacement
                ? PitStopPasteResult.Pasted : PitStopPasteResult.Unverified;
        }

        private static bool TryReadNativeSelection(IntPtr handle, out (string Text, int Start, int End) selection)
        {
            selection = default;
            int style = GetWindowLong(handle, StyleIndex);
            if ((style & (EditPassword | EditReadOnly)) != 0 || !IsWindowEnabled(handle) ||
                !TryReadNativeText(handle, out string text) ||
                SendMessageTimeout(handle, GetSelection, IntPtr.Zero, IntPtr.Zero,
                    MessageFlags, MessageTimeoutMs, out UIntPtr range) == IntPtr.Zero)
                return false;

            uint packed = (uint)range.ToUInt64();
            int start = (int)(packed & 0xffff);
            int end = (int)(packed >> 16);
            selection = (text, start, end);
            return start <= end && end <= text.Length;
        }

        private static bool TryReadNativeText(IntPtr handle, out string text)
        {
            var buffer = new StringBuilder(MaximumEditorLength + 1);
            bool success = ReadTextMessage(handle, GetText, new IntPtr(buffer.Capacity), buffer,
                MessageFlags, MessageTimeoutMs, out UIntPtr copied) != IntPtr.Zero &&
                copied.ToUInt64() < MaximumEditorLength;
            text = success ? buffer.ToString() : null;
            return success;
        }

        private static string ReadUiaText(AutomationElement element, ValuePattern valuePattern)
        {
            if (valuePattern != null)
            {
                try { return valuePattern.Current.Value; }
                catch (ElementNotAvailableException) { }
                catch (COMException) { }
                catch (InvalidOperationException) { }
            }

            try
            {
                if (element != null && element.TryGetCurrentPattern(TextPattern.Pattern, out object pattern))
                    return ((TextPattern)pattern).DocumentRange?.GetText(MaximumEditorLength);
            }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }
            catch (InvalidOperationException) { }
            catch (NotSupportedException) { }

            return null;
        }

        private static bool TryReadSelection(AutomationElement element, string text,
            out (string Text, int Start, int End) selection)
        {
            selection = (text, 0, 0);
            if (text == null)
                return false;
            if (text.Length == 0)
                return true;
            if (text.Length >= MaximumEditorLength)
                return false;

            try
            {
                if (!element.TryGetCurrentPattern(TextPattern.Pattern, out object pattern))
                    return false;
                var document = (TextPattern)pattern;
                var ranges = document.GetSelection();
                if (ranges == null || ranges.Length != 1)
                    return false;

                var before = document.DocumentRange;
                before.MoveEndpointByRange(TextPatternRangeEndpoint.End, ranges[0], TextPatternRangeEndpoint.Start);
                var after = document.DocumentRange;
                after.MoveEndpointByRange(TextPatternRangeEndpoint.Start, ranges[0], TextPatternRangeEndpoint.End);
                string prefix = before.GetText(MaximumEditorLength);
                string selected = ranges[0].GetText(MaximumEditorLength);
                string suffix = after.GetText(MaximumEditorLength);
                selection = (text, prefix.Length, prefix.Length + selected.Length);
                return string.Equals(prefix + selected + suffix, text, StringComparison.Ordinal);
            }
            catch (COMException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (NotSupportedException) { return false; }
        }

        private static string ReplaceSelectedText(string text, int start, int end, string code) =>
            text.Substring(0, start) + code + text.Substring(end);

        private static bool HasEditorAncestor(AutomationElement element, int pid)
        {
            var walker = TreeWalker.RawViewWalker;
            var parent = walker.GetParent(element);
            for (int depth = 0; depth < 16 && parent != null && parent.Current.ProcessId == pid; depth++)
            {
                var type = parent.Current.ControlType;
                if ((type == ControlType.Window || type == ControlType.Pane || type == ControlType.Group) &&
                    HasEditorCaption(parent.Current.Name))
                    return true;
                parent = walker.GetParent(parent);
            }
            return false;
        }

        internal static bool HasEditorCaption(string title) =>
            !string.IsNullOrWhiteSpace(title) &&
            title.IndexOf(" - Adobe Acrobat", StringComparison.OrdinalIgnoreCase) < 0 &&
            !title.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) &&
            (title.IndexOf("PitStop Pro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                title.Equals("PitStop", StringComparison.OrdinalIgnoreCase) ||
                title.StartsWith("Enfocus ", StringComparison.OrdinalIgnoreCase) ||
                title.StartsWith("动作列表", StringComparison.Ordinal) ||
                title.StartsWith("检查器", StringComparison.Ordinal) ||
                title.StartsWith("添加对象", StringComparison.Ordinal) ||
                title.StartsWith("全局更改", StringComparison.Ordinal) ||
                title.StartsWith("查找和替换", StringComparison.Ordinal) ||
                title.StartsWith("Action List", StringComparison.OrdinalIgnoreCase) ||
                title.StartsWith("Inspector", StringComparison.OrdinalIgnoreCase) ||
                title.StartsWith("Add Object", StringComparison.OrdinalIgnoreCase) ||
                title.StartsWith("Global Change", StringComparison.OrdinalIgnoreCase) ||
                title.StartsWith("Find and Replace", StringComparison.OrdinalIgnoreCase));

        private static string WindowTitle(IntPtr handle)
        {
            var buffer = new StringBuilder(256);
            GetWindowText(handle, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        private static string WindowClass(IntPtr handle)
        {
            var name = new StringBuilder(80);
            GetClassName(handle, name, name.Capacity);
            return name.ToString();
        }

        private static bool IsEnfocusWindow(IntPtr handle)
        {
            string name = WindowClass(handle);
            return name.StartsWith("Qt", StringComparison.Ordinal) &&
                name.IndexOf("Enfocus", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsNativeEdit(IntPtr handle)
        {
            string name = WindowClass(handle);
            return name.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public int Size;
            public uint Flags;
            public IntPtr Active;
            public IntPtr Focus;
            public IntPtr Capture;
            public IntPtr MenuOwner;
            public IntPtr MoveSize;
            public IntPtr Caret;
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam,
            uint flags, uint timeout, out UIntPtr result);

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr SendTextMessage(IntPtr window, uint message, IntPtr wParam, string text,
            uint flags, uint timeout, out UIntPtr result);

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public InputUnion Union;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
            [FieldOffset(0)] public HardwareInput Hardware;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int Dx;
            public int Dy;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort Vk;
            public ushort Scan;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HardwareInput
        {
            public uint Msg;
            public ushort ParamL;
            public ushort ParamH;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] inputs, int size);

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr ReadTextMessage(IntPtr window, uint message, IntPtr wParam, StringBuilder text,
            uint flags, uint timeout, out UIntPtr result);
    }
}
