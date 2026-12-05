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

        internal bool HasSameActionPreset(PitStopSerialOptions other) =>
            (ActionName?.Trim() ?? "") == (other.ActionName?.Trim() ?? "") &&
            (PitStopVersion?.Trim() ?? "") == (other.PitStopVersion?.Trim() ?? "") &&
            (TargetField?.Trim() ?? "") == (other.TargetField?.Trim() ?? "") &&
            (Variable ?? "") == (other.Variable ?? "");
    }
}
