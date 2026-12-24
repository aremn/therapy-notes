using System.ComponentModel;

namespace AudioRecorderTrayApp.Models
{
    public sealed class ChatMessage : INotifyPropertyChanged
    {
        private string? _text;

        public required bool IsMine { get; init; }
        public string Author => IsMine ? "Вы" : "Ассистент";

        /// <summary>Null while the assistant is thinking.</summary>
        public string? Text
        {
            get => _text;
            set
            {
                _text = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
