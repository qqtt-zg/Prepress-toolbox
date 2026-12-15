namespace WindowsFormsApp3.Models
{
    public enum PitStopDockEdge
    {
        None = 0,
        Left = 1,
        Right = 2,
        Top = 3
    }

    public sealed class PitStopSerialOptions
    {
        public bool Enabled { get; set; }
        public int? Left { get; set; }
        public int? Top { get; set; }
        /// <summary>屏幕边缘自动吸附停靠方向（None=自由位置，Left/Right/Top=贴边自动收起）。</summary>
        public PitStopDockEdge DockEdge { get; set; } = PitStopDockEdge.None;
        /// <summary>贴边后是否按图钉固定保持展开不自动缩回。</summary>
        public bool DockPinned { get; set; }
        /// <summary>「读当前页」时原稿备份与标色工作副本目录（留空则使用默认系统缓存目录）。</summary>
        public string BackupDirectory { get; set; }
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
        /// <summary>
        /// 检测到一式多份时，保存并移动/复制至监控若仅缺份数（页数=单份且尺寸、首尾码正常），
        /// 是否免弹窗直接按设定页序复制补齐并送入监控目录。
        /// </summary>
        public bool AutoDuplicateMissingCopies { get; set; }
        /// <summary>
        /// 自动补齐一式多份时的页序：false=1122 同号连出（默认）；true=123123 整套循环。
        /// </summary>
        public bool AutoDuplicateAlternatingCycle { get; set; }

        internal PitStopSerialOptions Clone() => new PitStopSerialOptions
        {
            Enabled = Enabled,
            Left = Left,
            Top = Top,
            DockEdge = DockEdge,
            DockPinned = DockPinned,
            BackupDirectory = BackupDirectory,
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
            AutoTagFirstCodeColor = AutoTagFirstCodeColor,
            AutoDuplicateMissingCopies = AutoDuplicateMissingCopies,
            AutoDuplicateAlternatingCycle = AutoDuplicateAlternatingCycle
        };

        internal bool HasSameActionPreset(PitStopSerialOptions other) =>
            (ActionName?.Trim() ?? "") == (other.ActionName?.Trim() ?? "") &&
            (PitStopVersion?.Trim() ?? "") == (other.PitStopVersion?.Trim() ?? "") &&
            (TargetField?.Trim() ?? "") == (other.TargetField?.Trim() ?? "") &&
            (Variable ?? "") == (other.Variable ?? "");
    }
}
