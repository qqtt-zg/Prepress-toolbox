namespace WindowsFormsApp3.Models
{
    public sealed class PitStopSerialOptions
    {
        public bool Enabled { get; set; }
        public int? Left { get; set; }
        public int? Top { get; set; }
        public string WorkDirectory { get; set; }
        public int TailWidth { get; set; } = 4;
        public bool SmartDiff { get; set; }
        public string Variable { get; set; } = "%Page Number%";
        public string ActionName { get; set; }
        public string PitStopVersion { get; set; }
        public string TargetField { get; set; }
        public bool ActionVerified { get; set; }
        public bool AutoCopy { get; set; }
        public bool AutoFillPreflight { get; set; }
        public bool IncludeDetectedPrefix { get; set; }
        /// <summary>
        /// false=保存关闭后移动到监控路径（默认）；true=保存关闭后复制到监控路径。
        /// </summary>
        public bool SendToMonitorCopy { get; set; }
        /// <summary>
        /// 读取或拖入 PDF 后是否自动将成品正文区首个码标为 C0 M88 Y0 K0 标记色。
        /// </summary>
        public bool AutoTagFirstCodeColor { get; set; } = true;

        internal PitStopSerialOptions Clone() => new PitStopSerialOptions
        {
            Enabled = Enabled,
            Left = Left,
            Top = Top,
            WorkDirectory = WorkDirectory,
            TailWidth = TailWidth,
            SmartDiff = SmartDiff,
            Variable = Variable,
            ActionName = ActionName,
            PitStopVersion = PitStopVersion,
            TargetField = TargetField,
            ActionVerified = ActionVerified,
            AutoCopy = AutoCopy,
            AutoFillPreflight = AutoFillPreflight,
            IncludeDetectedPrefix = IncludeDetectedPrefix,
            SendToMonitorCopy = SendToMonitorCopy,
            AutoTagFirstCodeColor = AutoTagFirstCodeColor
        };

        internal bool HasSameActionPreset(PitStopSerialOptions other) =>
            (ActionName?.Trim() ?? "") == (other.ActionName?.Trim() ?? "") &&
            (PitStopVersion?.Trim() ?? "") == (other.PitStopVersion?.Trim() ?? "") &&
            (TargetField?.Trim() ?? "") == (other.TargetField?.Trim() ?? "") &&
            (Variable ?? "") == (other.Variable ?? "");
    }
}
