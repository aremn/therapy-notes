using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AudioRecorderTrayApp.Services;
using NAudio.Wave;

namespace AudioRecorderTrayApp
{
    /// <summary>Makes a session from a finished audio file or transcript, and opens the viewers.</summary>
    public partial class AdminWindow : Window
    {
        public AdminWindow()
        {
            InitializeComponent();
        }

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void PickFile_Click(object sender, RoutedEventArgs e)
        {
            if (PickFile("Audio files (*.wav;*.mp3;*.m4a)|*.wav;*.mp3;*.m4a|All files (*.*)|*.*") is { } path)
                FilePathBox.Text = path;
        }

        private async void Transcribe_Click(object sender, RoutedEventArgs e)
        {
            var path = FilePathBox.Text;
            if (!File.Exists(path))
            {
                StatusText.Text = "Выберите существующий файл";
                return;
            }

            var isTherapist = (SpeakerCombo.SelectedItem as ComboBoxItem)?.Content is "therapist";
            await CreateSessionAsync(async () =>
            {
                // A session has two tracks. The file is one of them, the other speaker says nothing.
                var silence = CreateSilence();
                try
                {
                    var client = CurrentClientService.CurrentClient;
                    return await UploadOrchestrator.ProcessAndUploadAsync(isTherapist
                        ? new RecordedAudio(path, silence, 0, client, DateTime.UtcNow)
                        : new RecordedAudio(silence, path, 0, client, DateTime.UtcNow));
                }
                finally
                {
                    File.Delete(silence);
                }
            });
        }

        private async void UploadTranscript_Click(object sender, RoutedEventArgs e)
        {
            if (PickFile("Text files (*.txt)|*.txt|All files (*.*)|*.*") is { } path)
                await CreateSessionAsync(async () => await UploadOrchestrator.ProcessAndUploadTextAsync(await File.ReadAllTextAsync(path)));
        }

        private async Task CreateSessionAsync(Func<Task<UploadOrchestrator.Output>> process)
        {
            TranscribeButton.IsEnabled = UploadTranscript.IsEnabled = false;
            ProgressBar.Visibility = Visibility.Visible;
            StatusText.Text = "Обработка...";
            try
            {
                var session = await process();
                StatusText.Text = $"Готово: сессия {session.Id}, реплик: {session.Segments.Count}, длительность: {session.DurationSeconds} с";
                CopyToClipboard(session.Id);
            }
            catch (Exception ex)
            {
                Logger.Error($"The file was not processed: {ex}");
                StatusText.Text = $"Ошибка: {ex.Message}";
            }
            finally
            {
                TranscribeButton.IsEnabled = UploadTranscript.IsEnabled = true;
                ProgressBar.Visibility = Visibility.Collapsed;
            }
        }

        private void CopyToClipboard(string id)
        {
            try
            {
                System.Windows.Clipboard.SetText(id);
                StatusText.Text += ". ID скопирован.";
            }
            catch (ExternalException ex)
            {
                Logger.Warn($"Another program holds the clipboard: {ex.Message}");
            }
        }

        private static string? PickFile(string filter)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        private static string CreateSilence()
        {
            var path = Path.Combine(Path.GetTempPath(), $"silent_{Guid.NewGuid():N}.wav");
            var format = new WaveFormat(16000, 16, 1);
            using var writer = new WaveFileWriter(path, format);
            writer.Write(new byte[format.AverageBytesPerSecond], 0, format.AverageBytesPerSecond);
            return path;
        }

        private void OpenMappingViewer_Click(object sender, RoutedEventArgs e) => new MappingViewerWindow().Show();

        private void OpenDialogueViewer_Click(object sender, RoutedEventArgs e) => new DialogueViewerWindow().Show();
    }
}
