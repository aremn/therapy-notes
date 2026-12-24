using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp
{
    /// <summary>Questions to the assistant about one session.</summary>
    public partial class SessionChatView : System.Windows.Controls.UserControl
    {
        private readonly ObservableCollection<ChatMessage> _messages = new();
        private string _sessionId = string.Empty;

        public SessionChatView()
        {
            InitializeComponent();
            MessageItems.ItemsSource = _messages;
        }

        public bool IsOpen { get; private set; }
        public event Action? OpenChanged;

        internal IReadOnlyList<ChatMessage> Messages => _messages;

        public async Task ShowSessionAsync(string sessionId)
        {
            _sessionId = sessionId;
            _messages.Clear();
            // A question sent now would be replaced by the history.
            InputPanel.IsEnabled = false;
            try
            {
                var history = await ChatService.LoadHistoryAsync(sessionId);
                if (sessionId != _sessionId)
                    return;
                foreach (var message in history)
                    _messages.Add(message);
                MessagesScroll.ScrollToEnd();
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to load chat history: {ex.Message}");
            }
            finally
            {
                if (sessionId == _sessionId)
                    InputPanel.IsEnabled = true;
            }
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            IsOpen = !IsOpen;
            ChatPanel.Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;
            MinimizedBar.Visibility = IsOpen ? Visibility.Collapsed : Visibility.Visible;
            OpenChanged?.Invoke();
        }

        // Preview, because a text box that accepts new lines handles Enter before KeyDown gets here.
        private async void QuestionBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                return;
            e.Handled = true;
            await SendAsync();
        }

        private async void SendButton_Click(object sender, RoutedEventArgs e) => await SendAsync();

        private async Task SendAsync()
        {
            var question = QuestionBox.Text.Trim();
            if (question.Length == 0)
                return;

            QuestionBox.Clear();
            InputPanel.IsEnabled = false;
            var answer = new ChatMessage { IsMine = false };
            _messages.Add(new ChatMessage { IsMine = true, Text = question });
            _messages.Add(answer);
            MessagesScroll.ScrollToEnd();
            try
            {
                answer.Text = await ChatService.AskAboutAnalysisAsync(_sessionId, question) ?? "Не удалось получить ответ.";
            }
            catch (Exception ex)
            {
                answer.Text = $"Не удалось связаться с ассистентом: {ex.Message}";
                Logger.Error($"Chatbot error: {ex}");
            }
            finally
            {
                InputPanel.IsEnabled = true;
                QuestionBox.Focus();
                MessagesScroll.ScrollToEnd();
            }
        }
    }
}
