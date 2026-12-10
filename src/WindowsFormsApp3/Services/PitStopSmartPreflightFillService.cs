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
        public string FinishedWidthMm { get; set; }
        public string FinishedHeightMm { get; set; }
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
            "字号", "字体大小", "文字大小", "文本大小", "fontsize", "textsize"
        };

        private static readonly HashSet<string> FinishedWidthAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "成品宽度", "成品宽", "finishedwidth", "trimwidth"
        };

        private static readonly HashSet<string> FinishedHeightAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "成品高度", "成品高", "finishedheight", "trimheight"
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

        private readonly struct ResolvedVariableValue
        {
            public ResolvedVariableValue(string text, bool isNumeric = false, string numericText = null, string unitSuffix = null)
            {
                Text = text;
                IsNumeric = isNumeric;
                NumericText = numericText;
                UnitSuffix = unitSuffix;
            }

            public string Text { get; }
            public bool IsNumeric { get; }
            public string NumericText { get; }
            public string UnitSuffix { get; }
            public bool HasValue => !string.IsNullOrEmpty(Text);
        }

        internal static string ResolveValueForVariable(string variableLabel, PitStopSmartPreflightValues values)
        {
            var resolved = ResolveVariable(variableLabel, values);
            return resolved.HasValue ? resolved.Text : null;
        }

        private static ResolvedVariableValue ResolveVariable(string variableLabel, PitStopSmartPreflightValues values)
        {
            if (values == null)
                return default;
            string key = NormalizeVariableName(variableLabel);
            if (key.Length == 0)
                return default;

            if (TemplateAliases.Contains(key))
                return new ResolvedVariableValue(values.TemplateText);
            if (PageCountAliases.Contains(key))
                return NumericOnly(values.PageCount?.ToString(CultureInfo.InvariantCulture));
            if (TotalPiecesAliases.Contains(key))
                return NumericOnly(values.TotalPieces?.ToString(CultureInfo.InvariantCulture));
            if (FontSizeAliases.Contains(key))
                return NumericOnly(values.FontSizePt?.Trim());
            if (FinishedWidthAliases.Contains(key))
                return NumericWithUnit(values.FinishedWidthMm, "mm");
            if (FinishedHeightAliases.Contains(key))
                return NumericWithUnit(values.FinishedHeightMm, "mm");
            if (FontNameAliases.Contains(key))
                return new ResolvedVariableValue(values.FontName);
            if (FirstCodeAliases.Contains(key))
                return new ResolvedVariableValue(values.FirstCode);
            if (LastCodeAliases.Contains(key))
                return new ResolvedVariableValue(values.LastCode);
            if (OffsetAliases.Contains(key))
                return NumericOnly(values.Offset?.ToString(CultureInfo.InvariantCulture));
            if (WidthAliases.Contains(key))
                return NumericOnly(values.Width?.ToString(CultureInfo.InvariantCulture));
            return default;
        }

        private static ResolvedVariableValue NumericOnly(string numeric)
        {
            if (string.IsNullOrWhiteSpace(numeric))
                return default;
            string trimmed = numeric.Trim();
            return new ResolvedVariableValue(trimmed, isNumeric: true, numericText: trimmed);
        }

        private static ResolvedVariableValue NumericWithUnit(string numeric, string unitSuffix)
        {
            if (string.IsNullOrWhiteSpace(numeric))
                return default;
            string trimmed = numeric.Trim();
            return new ResolvedVariableValue($"{trimmed} {unitSuffix}", isNumeric: true, numericText: trimmed, unitSuffix: unitSuffix);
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
                var targetValue = ResolveVariable(label.Name, values);
                if (!targetValue.HasValue)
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

        private const double MmPerPoint = 25.4 / 72.0;
        private const double PointsPerMm = 72.0 / 25.4;

        internal static bool TryParseObservedNumeric(string observed, out double value, out string unit)
        {
            value = 0;
            unit = "";
            if (string.IsNullOrWhiteSpace(observed))
                return false;

            string trimmed = observed.Trim();
            int index = 0;
            if (index < trimmed.Length && (trimmed[index] == '+' || trimmed[index] == '-'))
                index++;
            bool hasDigit = false;
            bool hasDot = false;
            while (index < trimmed.Length)
            {
                char ch = trimmed[index];
                if (char.IsDigit(ch))
                {
                    hasDigit = true;
                    index++;
                }
                else if (ch == '.' && !hasDot)
                {
                    hasDot = true;
                    index++;
                }
                else
                {
                    break;
                }
            }

            if (!hasDigit)
                return false;

            string numberPart = trimmed.Substring(0, index);
            if (!double.TryParse(numberPart, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return false;

            unit = trimmed.Substring(index).Trim();
            return true;
        }

        /// <summary>
        /// 当向 PitStop 长度输入框写入毫米数值（如 65）后，若 PitStop 将该数值按内部 PDF 点（pt）解析并换算显示为
        /// 65 × (25.4/72) ≈ 22.9306 mm，则自动计算出对应的 pt 补偿值（65 × 72/25.4 ≈ 184.252），写入后 PitStop 即精确显示 65 mm。
        /// </summary>
        internal static string TryComputePtCompensatedInput(string observed, string expectedMmText, string expectedUnit)
        {
            if (!string.Equals(expectedUnit, "mm", StringComparison.OrdinalIgnoreCase))
                return null;
            if (!double.TryParse(expectedMmText?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double targetMm) ||
                targetMm <= 0)
                return null;
            if (!TryParseObservedNumeric(observed, out double observedVal, out string observedUnit))
                return null;
            if (!string.IsNullOrEmpty(observedUnit) &&
                !string.Equals(observedUnit, "mm", StringComparison.OrdinalIgnoreCase))
                return null;

            double interpretedAsPtInMm = targetMm * MmPerPoint;
            if (Math.Abs(observedVal - interpretedAsPtInMm) <= Math.Max(0.05, interpretedAsPtInMm * 0.01))
            {
                double ptValue = targetMm * PointsPerMm;
                return ptValue.ToString("0.####", CultureInfo.InvariantCulture);
            }
            return null;
        }

        internal static bool MatchesWrittenNumericValue(string observed, string expectedNumeric, string expectedUnit, bool requireUnit)
        {
            if (string.IsNullOrWhiteSpace(expectedNumeric))
                return false;
            if (!double.TryParse(expectedNumeric.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double expectedValue))
                return false;
            if (!TryParseObservedNumeric(observed, out double observedValue, out string unitPart))
                return false;
            if (Math.Abs(observedValue - expectedValue) >= 0.02)
                return false;

            if (!string.IsNullOrEmpty(expectedUnit))
            {
                if (unitPart.Length == 0)
                    return !requireUnit;
                return string.Equals(unitPart, expectedUnit, StringComparison.OrdinalIgnoreCase);
            }

            if (unitPart.Length == 0)
                return true;
            // 无强制单位时允许控件自动保留单位后缀（如 "pt"），但不能紧跟逗号/数字等歧义字符。
            return char.IsLetter(unitPart[0]);
        }

        internal static IReadOnlyList<(string Value, bool RequireUnit)> BuildWriteCandidates(string existingValue,
            string text, bool isNumeric, string numericText, string unitSuffix)
        {
            if (!isNumeric || string.IsNullOrWhiteSpace(numericText))
                return new[] { (text, false) };

            string cleanNumeric = numericText.Trim();
            if (!string.IsNullOrWhiteSpace(unitSuffix))
            {
                // 长度类变量优先按带单位格式写入（如 "80 mm"），避免受 PitStop 默认单位影响；
                // 若控件仅接受纯数字（如特定 SpinBox），再自动回退写入纯数字。
                return new[]
                {
                    ($"{cleanNumeric} {unitSuffix.Trim()}", true),
                    (cleanNumeric, false)
                };
            }

            string existingTrimmed = existingValue?.Trim() ?? "";
            if (existingTrimmed.EndsWith("pt", StringComparison.OrdinalIgnoreCase))
            {
                return new[]
                {
                    ($"{cleanNumeric} pt", false),
                    (cleanNumeric, false)
                };
            }

            return new[] { (cleanNumeric, false) };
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

        private static WriteInputOutcome TryWriteInput(AutomationElement element, ResolvedVariableValue target, bool isSpinner,
            Func<bool> isCurrent, CancellationToken token)
        {
            try
            {
                if (element.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern))
                {
                    var vp = (ValuePattern)pattern;
                    if (vp.Current.IsReadOnly)
                        return WriteInputOutcome.Failed;

                    string existing = vp.Current.Value ?? "";
                    var candidates = BuildWriteCandidates(existing, target.Text, target.IsNumeric, target.NumericText, target.UnitSuffix);
                    bool triedPtCompensation = false;
                    foreach (var attempt in candidates)
                    {
                        if (!isCurrent())
                            return WriteInputOutcome.TargetChanged;
                        token.ThrowIfCancellationRequested();
                        vp.SetValue(attempt.Value);
                        Thread.Sleep(30);
                        string observed = vp.Current.Value ?? "";
                        bool matched = target.IsNumeric
                            ? MatchesWrittenNumericValue(observed, target.NumericText, target.UnitSuffix, attempt.RequireUnit)
                            : MatchesWrittenValue(observed, attempt.Value, isSpinner);
                        if (matched)
                            return WriteInputOutcome.Written;

                        // PitStop 长度变量框（如成品宽度/高度）经 UIA ValuePattern 传入数值时，可能按内部 PDF 点（pt）解析，
                        // 导致 65 mm 被显示成 22.9306 mm；检测到该换算特征时立刻改写对应的 pt 数值并复验显示值为 65 mm。
                        if (target.IsNumeric && !triedPtCompensation)
                        {
                            string ptCompensated = TryComputePtCompensatedInput(observed, target.NumericText, target.UnitSuffix);
                            if (!string.IsNullOrEmpty(ptCompensated))
                            {
                                triedPtCompensation = true;
                                if (!isCurrent())
                                    return WriteInputOutcome.TargetChanged;
                                token.ThrowIfCancellationRequested();
                                vp.SetValue(ptCompensated);
                                Thread.Sleep(30);
                                string observedAfterPt = vp.Current.Value ?? "";
                                if (MatchesWrittenNumericValue(observedAfterPt, target.NumericText, target.UnitSuffix, requireUnit: false))
                                    return WriteInputOutcome.Written;
                            }
                        }
                    }

                    return WriteInputOutcome.Failed;
                }

                string numericSource = target.IsNumeric ? target.NumericText : target.Text;
                if (isSpinner && double.TryParse(numericSource, NumberStyles.Float, CultureInfo.InvariantCulture, out double numeric) &&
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
                    double observedRange = rvp.Current.Value;
                    if (Math.Abs(observedRange - numeric) < 0.02)
                        return WriteInputOutcome.Written;

                    if (string.Equals(target.UnitSuffix, "mm", StringComparison.OrdinalIgnoreCase) &&
                        Math.Abs(observedRange - numeric * MmPerPoint) <= Math.Max(0.05, numeric * MmPerPoint * 0.01))
                    {
                        if (!isCurrent())
                            return WriteInputOutcome.TargetChanged;
                        token.ThrowIfCancellationRequested();
                        rvp.SetValue(numeric * PointsPerMm);
                        Thread.Sleep(30);
                        return Math.Abs(rvp.Current.Value - numeric) < 0.02
                            ? WriteInputOutcome.Written
                            : WriteInputOutcome.Failed;
                    }
                    return WriteInputOutcome.Failed;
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
