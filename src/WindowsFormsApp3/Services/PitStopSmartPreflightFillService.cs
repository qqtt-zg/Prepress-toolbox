using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Services
{
    internal enum PitStopSmartPreflightFillStatus
    {
        NoDialog,
        NotVariableDialog,
        NoMatchingVariables,
        Filled,
        PartialFailed,
        TargetChanged
    }

    internal sealed class PitStopSmartPreflightValues
    {
        public string TemplateText { get; set; }
        public string FirstCode { get; set; }
        public string LastCode { get; set; }
        public long? PageCount { get; set; }
        public long? TotalPieces { get; set; }
        public int? Width { get; set; }
        public long? Offset { get; set; }
        public string FontSizePt { get; set; }
        public string FontName { get; set; }
    }

    internal sealed class PitStopSmartPreflightFillResult
    {
        public PitStopSmartPreflightFillStatus Status { get; set; }
        public IntPtr DialogHandle { get; set; }
        public IReadOnlyList<string> FilledLabels { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> FailedLabels { get; set; } = Array.Empty<string>();
    }

    /// <summary>
    /// 识别 PitStop Pro 运行动作时弹出的「Enfocus 智能预检」变量输入窗口，
    /// 按每行左侧变量名自动匹配右侧输入框/可编辑下拉框并一次性填写。
    /// </summary>
    internal static class PitStopSmartPreflightFillService
    {
        private static readonly HashSet<string> TemplateAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "文本", "流水号", "序列号", "字段", "内容", "流水号字段", "text", "serial", "sn"
        };

        private static readonly HashSet<string> PageCountAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "页数", "页码数", "号数", "数量", "pages", "pagecount", "count"
        };

        private static readonly HashSet<string> TotalPiecesAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "总张数", "总份数", "张数", "totalpieces", "pieces"
        };

        private static readonly HashSet<string> FontSizeAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "字号", "字体大小", "文字大小", "fontsize"
        };

        private static readonly HashSet<string> FontNameAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "字体", "字体名", "字体名称", "font", "fontname"
        };

        private static readonly HashSet<string> FirstCodeAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "首码", "起始码", "起号", "firstcode", "startcode"
        };

        private static readonly HashSet<string> LastCodeAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "尾码", "结束码", "止号", "lastcode", "endcode"
        };

        private static readonly HashSet<string> OffsetAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "偏移", "偏移量", "offset"
        };

        private static readonly HashSet<string> WidthAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "位数", "补零位数", "width", "padding"
        };

        internal static bool IsSmartPreflightTitle(string title) =>
            !string.IsNullOrWhiteSpace(title) &&
            (title.IndexOf("智能预检", StringComparison.Ordinal) >= 0 ||
             title.IndexOf("Smart Preflight", StringComparison.OrdinalIgnoreCase) >= 0);

        internal static string NormalizeVariableName(string label)
        {
            if (string.IsNullOrWhiteSpace(label))
                return "";
            return label.Trim().TrimEnd(':', '：').Trim();
        }

        internal static string ResolveValueForVariable(string variableLabel, PitStopSmartPreflightValues values)
        {
            if (values == null)
                return null;
            string key = NormalizeVariableName(variableLabel);
            if (key.Length == 0)
                return null;

            if (TemplateAliases.Contains(key))
                return values.TemplateText;
            if (PageCountAliases.Contains(key))
                return values.PageCount?.ToString(CultureInfo.InvariantCulture);
            if (TotalPiecesAliases.Contains(key))
                return values.TotalPieces?.ToString(CultureInfo.InvariantCulture);
            if (FontSizeAliases.Contains(key))
                return values.FontSizePt;
            if (FontNameAliases.Contains(key))
                return values.FontName;
            if (FirstCodeAliases.Contains(key))
                return values.FirstCode;
            if (LastCodeAliases.Contains(key))
                return values.LastCode;
            if (OffsetAliases.Contains(key))
                return values.Offset?.ToString(CultureInfo.InvariantCulture);
            if (WidthAliases.Contains(key))
                return values.Width?.ToString(CultureInfo.InvariantCulture);
            return null;
        }

        internal static IntPtr TryFindActiveVariableDialog(int? preferredAcrobatPid)
        {
            IntPtr window = GetForegroundWindow();
            return IsActiveVariableDialog(window, preferredAcrobatPid) ? window : IntPtr.Zero;
        }

        private static bool IsActiveVariableDialog(IntPtr window, int? preferredAcrobatPid)
        {
            if (window == IntPtr.Zero || GetForegroundWindow() != window || !IsWindowVisible(window) ||
                GetWindowThreadProcessId(window, out int pid) == 0 ||
                (preferredAcrobatPid.HasValue ? pid != preferredAcrobatPid.Value : !IsAcrobatProcess(pid)))
                return false;

            string cls = WindowClass(window);
            return cls.StartsWith("Qt", StringComparison.Ordinal) &&
                cls.IndexOf("Enfocus", StringComparison.OrdinalIgnoreCase) >= 0 &&
                IsSmartPreflightTitle(WindowTitle(window));
        }

        internal static PitStopSmartPreflightFillResult FillDialog(IntPtr dialogHandle,
            PitStopSmartPreflightValues values, Func<bool> verifyEditor, CancellationToken token)
        {
            if (dialogHandle == IntPtr.Zero || !IsWindowVisible(dialogHandle) || values == null)
                return new PitStopSmartPreflightFillResult { Status = PitStopSmartPreflightFillStatus.NoDialog };

            token.ThrowIfCancellationRequested();
            bool IsCurrent() => IsActiveVariableDialog(dialogHandle, null) && verifyEditor();
            if (!IsCurrent())
                return new PitStopSmartPreflightFillResult { Status = PitStopSmartPreflightFillStatus.TargetChanged };

            AutomationElement window;
            try
            {
                window = AutomationElement.FromHandle(dialogHandle);
                if (window == null ||
                    string.Equals(window.Current.ClassName, "QMessageBox", StringComparison.Ordinal))
                {
                    return new PitStopSmartPreflightFillResult
                    {
                        Status = PitStopSmartPreflightFillStatus.NotVariableDialog,
                        DialogHandle = dialogHandle
                    };
                }
            }
            catch (ElementNotAvailableException)
            {
                return new PitStopSmartPreflightFillResult { Status = PitStopSmartPreflightFillStatus.NoDialog };
            }
            catch (COMException)
            {
                return new PitStopSmartPreflightFillResult { Status = PitStopSmartPreflightFillStatus.NoDialog };
            }

            // 仅在 Enfocus 智能预检的变量列表容器（GmvVariablesOverviewPane）中查找变量行，避免误碰确认提示框。
            AutomationElement scope = null;
            try
            {
                scope = window.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ClassNameProperty, "GmvVariablesOverviewPane"));
            }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }

            if (scope == null)
            {
                return new PitStopSmartPreflightFillResult
                {
                    Status = PitStopSmartPreflightFillStatus.NotVariableDialog,
                    DialogHandle = dialogHandle
                };
            }

            var labels = new List<(string Name, Rect Bounds)>();
            var inputs = new List<(AutomationElement Element, Rect Bounds, bool IsSpinner)>();
            var spinnerBounds = new List<Rect>();
            try
            {
                var descendants = scope.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
                var rawInputs = new List<(AutomationElement Element, Rect Bounds, bool IsSpinner)>();
                foreach (AutomationElement item in descendants)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        var cur = item.Current;
                        if (cur.IsOffscreen)
                            continue;
                        Rect rect = cur.BoundingRectangle;
                        if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
                            continue;

                        if (cur.ControlType == ControlType.Text && !string.IsNullOrWhiteSpace(cur.Name))
                        {
                            labels.Add((cur.Name, rect));
                        }
                        else if (cur.IsEnabled && !cur.IsPassword &&
                            (cur.ControlType == ControlType.Edit || cur.ControlType == ControlType.Spinner))
                        {
                            bool isSpinner = cur.ControlType == ControlType.Spinner;
                            rawInputs.Add((item, rect, isSpinner));
                            if (isSpinner)
                                spinnerBounds.Add(rect);
                        }
                    }
                    catch (ElementNotAvailableException) { }
                    catch (COMException) { }
                }

                // Qt QSpinBox 会同时暴露外层 Spinner 与内部 Edit：若外层支持写值则忽略内部重复 Edit，避免错位匹配。
                var writableSpinners = new List<Rect>();
                foreach (var candidate in rawInputs)
                {
                    if (!candidate.IsSpinner)
                        continue;
                    if (SupportsWritableValue(candidate.Element))
                    {
                        inputs.Add(candidate);
                        writableSpinners.Add(candidate.Bounds);
                    }
                }
                foreach (var candidate in rawInputs)
                {
                    if (candidate.IsSpinner)
                        continue;
                    bool nestedInWritableSpinner = writableSpinners.Any(box => ContainsBounds(box, candidate.Bounds));
                    if (!nestedInWritableSpinner)
                        inputs.Add(candidate);
                }
            }
            catch (ElementNotAvailableException)
            {
                return new PitStopSmartPreflightFillResult { Status = PitStopSmartPreflightFillStatus.NoDialog };
            }
            catch (COMException)
            {
                return new PitStopSmartPreflightFillResult { Status = PitStopSmartPreflightFillStatus.NoDialog };
            }

            var filled = new List<string>();
            var failed = new List<string>();
            var usedInputs = new HashSet<int>();
            var inputRects = inputs.Select(item => item.Bounds).ToList();

            // 按从上到下的行顺序逐一匹配每个变量名右侧紧邻且垂直最对齐的输入控件。
            foreach (var label in labels.OrderBy(item => item.Bounds.Top))
            {
                token.ThrowIfCancellationRequested();
                string targetValue = ResolveValueForVariable(label.Name, values);
                if (string.IsNullOrEmpty(targetValue))
                    continue;

                int matchedIndex = FindBestInputIndex(label.Bounds, inputRects, usedInputs);
                if (matchedIndex < 0)
                    continue;

                var candidate = inputs[matchedIndex];
                usedInputs.Add(matchedIndex);
                string cleanName = NormalizeVariableName(label.Name);
                if (!IsCurrent())
                    return new PitStopSmartPreflightFillResult { Status = PitStopSmartPreflightFillStatus.TargetChanged, DialogHandle = dialogHandle };

                var outcome = TryWriteInput(candidate.Element, targetValue, candidate.IsSpinner, IsCurrent, token);
                if (outcome == WriteInputOutcome.TargetChanged)
                    return new PitStopSmartPreflightFillResult { Status = PitStopSmartPreflightFillStatus.TargetChanged, DialogHandle = dialogHandle };
                if (outcome == WriteInputOutcome.Written)
                    filled.Add(cleanName);
                else
                    failed.Add(cleanName);
            }

            if (filled.Count == 0 && failed.Count == 0)
            {
                return new PitStopSmartPreflightFillResult
                {
                    Status = PitStopSmartPreflightFillStatus.NoMatchingVariables,
                    DialogHandle = dialogHandle
                };
            }

            return new PitStopSmartPreflightFillResult
            {
                Status = failed.Count == 0
                    ? PitStopSmartPreflightFillStatus.Filled
                    : PitStopSmartPreflightFillStatus.PartialFailed,
                DialogHandle = dialogHandle,
                FilledLabels = filled,
                FailedLabels = failed
            };
        }

        private enum WriteInputOutcome
        {
            Written,
            Failed,
            TargetChanged
        }

        internal static bool MatchesWrittenValue(string observed, string expected, bool isSpinner)
        {
            if (observed == null || expected == null)
                return false;
            if (string.Equals(observed, expected, StringComparison.Ordinal))
                return true;
            if (!isSpinner)
                return false;

            string trimmed = observed.Trim();
            if (!trimmed.StartsWith(expected, StringComparison.Ordinal))
                return false;
            if (trimmed.Length == expected.Length)
                return true;

            // Spinner 可能自动附带单位后缀（如 "5 pt"），但后续绝不能紧跟数字或小数点（防止把 "50 pt" 误判为 "5"）。
            char next = trimmed[expected.Length];
            return !char.IsDigit(next) && next != '.' && next != ',';
        }

        internal static int FindBestInputIndex(Rect labelBounds, IReadOnlyList<Rect> inputBounds, HashSet<int> usedIndices)
        {
            double labelCenterY = (labelBounds.Top + labelBounds.Bottom) / 2.0;
            int bestIndex = -1;
            double bestDistanceY = double.MaxValue;
            double bestLeft = double.MaxValue;

            for (int i = 0; i < inputBounds.Count; i++)
            {
                if (usedIndices != null && usedIndices.Contains(i))
                    continue;
                Rect box = inputBounds[i];
                if (box.Left < labelBounds.Right - 4)
                    continue;

                double inputCenterY = (box.Top + box.Bottom) / 2.0;
                double distanceY = Math.Abs(inputCenterY - labelCenterY);
                bool centerInsideInput = labelCenterY >= box.Top - 2 && labelCenterY <= box.Bottom + 2;
                double compactTolerance = Math.Min(labelBounds.Height, box.Height) * 0.75 + 4;
                if (!centerInsideInput && distanceY > compactTolerance)
                    continue;

                if (bestIndex < 0 ||
                    distanceY < bestDistanceY - 1.0 ||
                    (Math.Abs(distanceY - bestDistanceY) <= 1.0 && box.Left < bestLeft))
                {
                    bestIndex = i;
                    bestDistanceY = distanceY;
                    bestLeft = box.Left;
                }
            }

            return bestIndex;
        }

        private static bool ContainsBounds(Rect outer, Rect inner) =>
            inner.Left >= outer.Left - 2 && inner.Top >= outer.Top - 2 &&
            inner.Right <= outer.Right + 2 && inner.Bottom <= outer.Bottom + 2;

        private static bool SupportsWritableValue(AutomationElement element)
        {
            try
            {
                if (element.TryGetCurrentPattern(ValuePattern.Pattern, out object vpObj))
                    return !((ValuePattern)vpObj).Current.IsReadOnly;
                if (element.TryGetCurrentPattern(RangeValuePattern.Pattern, out object rvpObj))
                    return !((RangeValuePattern)rvpObj).Current.IsReadOnly;
                return false;
            }
            catch (ElementNotAvailableException) { return false; }
            catch (COMException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        private static WriteInputOutcome TryWriteInput(AutomationElement element, string value, bool isSpinner,
            Func<bool> isCurrent, CancellationToken token)
        {
            try
            {
                if (element.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern))
                {
                    var vp = (ValuePattern)pattern;
                    if (vp.Current.IsReadOnly)
                        return WriteInputOutcome.Failed;

                    if (!isCurrent())
                        return WriteInputOutcome.TargetChanged;
                    token.ThrowIfCancellationRequested();
                    vp.SetValue(value);
                    Thread.Sleep(30);
                    string observed = vp.Current.Value ?? "";
                    return MatchesWrittenValue(observed, value, isSpinner)
                        ? WriteInputOutcome.Written
                        : WriteInputOutcome.Failed;
                }

                if (isSpinner && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double numeric) &&
                    element.TryGetCurrentPattern(RangeValuePattern.Pattern, out object rangePattern))
                {
                    var rvp = (RangeValuePattern)rangePattern;
                    if (rvp.Current.IsReadOnly)
                        return WriteInputOutcome.Failed;

                    if (!isCurrent())
                        return WriteInputOutcome.TargetChanged;
                    token.ThrowIfCancellationRequested();
                    rvp.SetValue(numeric);
                    Thread.Sleep(30);
                    return Math.Abs(rvp.Current.Value - numeric) < 0.001
                        ? WriteInputOutcome.Written
                        : WriteInputOutcome.Failed;
                }

                return WriteInputOutcome.Failed;
            }
            catch (ElementNotAvailableException) { return WriteInputOutcome.TargetChanged; }
            catch (COMException) { return WriteInputOutcome.Failed; }
            catch (InvalidOperationException) { return WriteInputOutcome.Failed; }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                LogHelper.Warn($"PitStop 智能预检变量写入异常: {ex.Message}");
                return WriteInputOutcome.Failed;
            }
        }

        private static bool IsAcrobatProcess(int pid)
        {
            try
            {
                using (var process = Process.GetProcessById(pid))
                {
                    return string.Equals(process.ProcessName, "Acrobat", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(process.ProcessName, "AcroRd32", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        private static string WindowTitle(IntPtr handle)
        {
            var buffer = new StringBuilder(256);
            GetWindowText(handle, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        private static string WindowClass(IntPtr handle)
        {
            var buffer = new StringBuilder(128);
            GetClassName(handle, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
    }
}
