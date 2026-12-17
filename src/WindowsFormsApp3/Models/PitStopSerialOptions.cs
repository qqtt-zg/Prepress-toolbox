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
        /// <summary>保存送监控核对首尾流水号时是否跳过前缀检查（仅校验纯号码本体）。</summary>
        public bool SkipVerifySerialPrefix { get; set; }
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
        /// <summary>Excel 流水号对照表：自定义文件名列名（逗号分隔，留空使用默认别名）。</summary>
        public string ExcelFileNameColumns { get; set; }
        /// <summary>Excel 流水号对照表：自定义流水号范围列名（逗号分隔，留空使用默认别名）。</summary>
        public string ExcelSerialRangeColumns { get; set; }
        /// <summary>Excel 流水号对照表：自定义规格/成品尺寸列名（逗号分隔，留空使用默认别名）。</summary>
        public string ExcelSpecColumns { get; set; }
        /// <summary>Excel 流水号对照表：自定义采购/订单数量列名（逗号分隔，留空使用默认别名）。</summary>
        public string ExcelQuantityColumns { get; set; }
        /// <summary>上次手动选择 Excel 对照表的目录（仅用于文件选择框默认定位，不自动加载表格）。</summary>
        public string LastExcelLookupDirectory { get; set; }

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
            SkipVerifySerialPrefix = SkipVerifySerialPrefix,
            SendToMonitorCopy = SendToMonitorCopy,
            AutoTagFirstCodeColor = AutoTagFirstCodeColor,
            AutoDuplicateMissingCopies = AutoDuplicateMissingCopies,
            AutoDuplicateAlternatingCycle = AutoDuplicateAlternatingCycle,
            ExcelFileNameColumns = ExcelFileNameColumns,
            ExcelSerialRangeColumns = ExcelSerialRangeColumns,
            ExcelSpecColumns = ExcelSpecColumns,
            ExcelQuantityColumns = ExcelQuantityColumns,
            LastExcelLookupDirectory = LastExcelLookupDirectory
        };

        internal bool HasSameActionPreset(PitStopSerialOptions other) =>
            (ActionName?.Trim() ?? "") == (other.ActionName?.Trim() ?? "") &&
            (PitStopVersion?.Trim() ?? "") == (other.PitStopVersion?.Trim() ?? "") &&
            (TargetField?.Trim() ?? "") == (other.TargetField?.Trim() ?? "") &&
            (Variable ?? "") == (other.Variable ?? "");
    }
}
