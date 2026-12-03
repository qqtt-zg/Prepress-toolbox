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
    }
}
