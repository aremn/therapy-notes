using System.ComponentModel;

namespace AudioRecorderTrayApp.Models
{
    /// <summary>One bubble of the transcript.</summary>
    public sealed class TranscriptLine : INotifyPropertyChanged
    {
        private bool _isHighlighted;

        public required bool IsTherapist { get; init; }
        public required string Text { get; init; }
        public string? Time { get; init; }

        public bool IsHighlighted
        {
            get => _isHighlighted;
            set
            {
                _isHighlighted = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHighlighted)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
