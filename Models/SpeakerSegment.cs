using System;
namespace AudioRecorderTrayApp.Models
{
    public sealed class SpeakerSegment
    {
        public string Speaker { get; set; } = "unknown";
        public string Text { get; set; } = string.Empty;
        public double Start { get; set; }
        public double End { get; set; }
        public override string ToString() => $"{Speaker} [{Start:F2}-{End:F2}]: {Text}";
    }
}