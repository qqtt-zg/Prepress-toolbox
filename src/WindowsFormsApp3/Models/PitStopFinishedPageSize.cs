using System.Drawing;

namespace WindowsFormsApp3.Models
{
    internal readonly struct PitStopFinishedPageSize
    {
        public PitStopFinishedPageSize(SizeF millimeters, string box)
        {
            Millimeters = millimeters;
            Box = box;
        }

        public SizeF Millimeters { get; }
        public string Box { get; }
        public bool IsValid => !Millimeters.IsEmpty;
    }
}
