using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp
{
    public partial class SessionReportView : System.Windows.Controls.UserControl
    {
        /// <summary>A titled part of the report: a bulleted list or one paragraph.</summary>
        public sealed record Section(string Title, IReadOnlyList<string> Items, bool HasBullets);

        private string _sessionId;
        private List<TranscriptLine> _lines = new();
        private CancellationTokenSource _waiting = new();

        public SessionReportView(string sessionId, string transcriptPlainText)
        {
            InitializeComponent();
            _sessionId = sessionId;

            Chat.OpenChanged += ResizeChat;
            TextUploader.AnalysisCompleted += OnAnalysisCompleted;
            TextUploader.AnalysisFailed += OnAnalysisFailed;
            RemoteLinkStore.Linked += OnRemoteLinked;
            ThemeManager.ThemeChanged += OnThemeChanged;
            Unloaded += (_, _) =>
            {
                _waiting.Cancel();
                TextUploader.AnalysisCompleted -= OnAnalysisCompleted;
                TextUploader.AnalysisFailed -= OnAnalysisFailed;
                RemoteLinkStore.Linked -= OnRemoteLinked;
                ThemeManager.ThemeChanged -= OnThemeChanged;
            };

            ShowSession(transcriptPlainText);
        }

        private void ShowSession(string transcript)
        {
            var names = MappingStore.Load(_sessionId);
            _lines = SegmentsStore.Load(_sessionId) is { Count: > 0 } segments
                ? TranscriptLines.FromSegments(segments, names)
                : TranscriptLines.FromText(transcript, names);
            TranscriptItems.ItemsSource = _lines;
            _ = ShowAnalysisAsync();
            _ = Chat.ShowSessionAsync(_sessionId);
        }

        private async Task ShowAnalysisAsync()
        {
            _waiting.Cancel();
            _waiting = new CancellationTokenSource();
            var waiting = _waiting.Token;
            if (TextUploader.IsSending(_sessionId))
            {
                ShowStatus("Отправляем сессию на анализ...");
                return;
            }

            if (SessionStore.AwaitsUpload(_sessionId))
            {
                ShowStatus("Сессия не отправлена на анализ.", canSend: true);
                return;
            }

            ShowStatus("Ждём анализ сессии...");
            try
            {
                var report = await AnalysisReports.WaitAsync(_sessionId, waiting);
                if (waiting.IsCancellationRequested)
                    return;
                if (report != null)
                    BindReport(report);
                else
                    ShowStatus("Анализ ещё не готов. Откройте сессию позже.");
            }
            catch (OperationCanceledException)
            {
                // The view was closed or has started waiting again.
            }
        }

        private async void SendAgain_Click(object sender, RoutedEventArgs e)
        {
            var sending = UploadOrchestrator.SendAgainAsync(_sessionId);
            _ = ShowAnalysisAsync();
            await sending;
        }

        private void ShowStatus(string text, bool canSend = false)
        {
            SendAgainButton.Visibility = VisibleIf(canSend);
            AnalysisStatusText.Text = text;
            AnalysisStatusPanel.Visibility = Visibility.Visible;
            DetailsPanel.Visibility = Visibility.Collapsed;
        }

        private void OnAnalysisCompleted(string localId, string sessionId) => Dispatcher.InvokeAsync(() =>
        {
            if (sessionId == _sessionId)
                _ = ShowAnalysisAsync();
        });

        private void OnAnalysisFailed(string localId) => Dispatcher.InvokeAsync(() =>
        {
            if (localId == _sessionId)
                _ = ShowAnalysisAsync();
        });

        private void OnRemoteLinked(string localId, string remoteId) => Dispatcher.InvokeAsync(() =>
        {
            if (!string.Equals(localId, _sessionId, StringComparison.OrdinalIgnoreCase))
                return;
            _sessionId = remoteId;
            ShowSession(DialogueFormatter.RemoveLineNumbers(DialogueStore.Load(remoteId) ?? string.Empty));
        });

        private void OnThemeChanged(Theme theme)
        {
            if (EmotionsPlot.Model is not { } model)
                return;
            EmotionsChart.ApplyTheme(model, this);
            EmotionsPlot.InvalidatePlot(true);
        }

        internal void BindReport(AnalysisReport report)
        {
            _waiting.Cancel();
            AnalysisStatusPanel.Visibility = Visibility.Collapsed;
            DetailsPanel.Visibility = Visibility.Visible;

            SummaryText.Text = string.IsNullOrWhiteSpace(report.Summary) ? "Резюме не было сгенерировано." : report.Summary;

            KeyTopicsList.ItemsSource = report.KeyTopicsWithTimestamps;
            NoKeyTopicsText.Visibility = VisibleIf(report.KeyTopicsWithTimestamps is not { Count: > 0 });

            var emotions = report.EmotionAnalysis;
            EmotionInterpretationText.Text = string.IsNullOrWhiteSpace(emotions?.Interpretation)
                ? "Интерпретация динамики эмоций отсутствует."
                : emotions.Interpretation;
            var chart = emotions?.ChartData is { Segments.Count: > 0 } data ? EmotionsChart.Build(data) : null;
            if (chart != null)
                EmotionsChart.ApplyTheme(chart, this);
            EmotionsPlot.Model = chart;
            EmotionsPlot.Visibility = VisibleIf(chart != null);
            NoChartDataText.Visibility = VisibleIf(chart == null);

            var client = report.ClientAnalysis;
            ClientAnalysisItems.ItemsSource = Sections(
                List("Активные схемы:", client?.ActiveSchemas),
                List("Режимы:", client?.Modes),
                List("Копинг-стратегии:", client?.CopingStrategies));
            var session = report.SessionAnalysis;
            SessionAnalysisItems.ItemsSource = Sections(
                List("Техники терапевта:", session?.TherapistTechniques),
                Paragraph("Рабочий альянс:", session?.WorkingAlliance),
                Paragraph("Домашнее задание:", session?.Homework));
            var therapist = report.TherapistAnalysis;
            TherapistAnalysisItems.ItemsSource = Sections(
                List("Сильные стороны:", therapist?.Strengths),
                List("Зоны роста:", therapist?.GrowthAreas),
                Paragraph("Схемы/режимы терапевта:", therapist?.TherapistSchemasAndModes));

            BindSpeechBalance(report.SpeechBalanceRatio);
        }

        private static Section List(string title, List<string>? items) =>
            new(title, items?.Where(item => !string.IsNullOrWhiteSpace(item)).ToList() ?? [], HasBullets: true);

        private static Section Paragraph(string title, string? text) =>
            new(title, string.IsNullOrWhiteSpace(text) ? [] : [text], HasBullets: false);

        private static List<Section> Sections(params Section[] sections) => sections.Where(section => section.Items.Count > 0).ToList();

        private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

        private void BindSpeechBalance(double? ratio)
        {
            SpeechBalancePanel.Visibility = VisibleIf(ratio != null);
            if (ratio is not { } client)
                return;
            ClientSpeechColumn.Width = new GridLength(client, GridUnitType.Star);
            TherapistSpeechColumn.Width = new GridLength(1 - client, GridUnitType.Star);
            ClientSpeechText.Text = $"{client:P0}";
            TherapistSpeechText.Text = $"{1 - client:P0}";
        }

        private void ResizeChat()
        {
            ChatSplitter.Visibility = VisibleIf(Chat.IsOpen);
            ChatRow.Height = Chat.IsOpen ? new GridLength(300) : GridLength.Auto;
            ChatRow.MinHeight = Chat.IsOpen ? 150 : 0;
            ChatRow.MaxHeight = Chat.IsOpen ? 600 : double.PositiveInfinity;
        }

        private void KeyTopic_Click(object sender, MouseButtonEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is KeyTopic topic)
                HighlightLine(TranscriptLines.LineNumber(topic));
        }

        internal void HighlightLine(int? number)
        {
            if (number is not { } index || index >= _lines.Count)
                return;
            foreach (var line in _lines)
                line.IsHighlighted = line == _lines[index];
            (TranscriptItems.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement)?.BringIntoView();
        }
    }
}
