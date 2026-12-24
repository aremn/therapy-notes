using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Input;
using System.Runtime.CompilerServices;
using AudioRecorderTrayApp.Services;
using MaterialDesignThemes.Wpf;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using Postgrest.Attributes;
using Postgrest.Models;
using Newtonsoft.Json.Linq;
using System.Collections.ObjectModel;
using Newtonsoft.Json;   
using OxyPlot.Legends; 


namespace AudioRecorderTrayApp
{
    #region Data Transfer Objects (DTOs) for Analysis Report

    // Accepts either a JSON array of strings or a single string; returns a List<string>.
    public sealed class FlexibleStringListConverter : System.Text.Json.Serialization.JsonConverter<List<string>>
    {
        public override List<string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return new List<string>();

            if (reader.TokenType == JsonTokenType.StartArray)
            {
                var list = new List<string>();
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndArray)
                        break;
                    // Parse full element to preserve numbers/bools/objects as string
                    using (var elemDoc = System.Text.Json.JsonDocument.ParseValue(ref reader))
                    {
                        list.Add(elemDoc.RootElement.ToString());
                    }
                }
                return list;
            }

            if (reader.TokenType == JsonTokenType.String)
            {
                var s = reader.GetString() ?? string.Empty;
                // If string looks like a JSON array, try to parse it; else split by commas
                if (s.Length > 0 && s.TrimStart().StartsWith("["))
                {
                    try
                    {
                        var parsed = System.Text.Json.JsonSerializer.Deserialize<List<string>>(s, options);
                        return parsed ?? new List<string>();
                    }
                    catch
                    {
                        // fall back to splitting
                    }
                }
                var parts = s.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var list = new List<string>(parts.Length);
                foreach (var p in parts)
                {
                    var item = p.Trim();
                    if (item.Length > 0)
                        list.Add(item);
                }
                if (list.Count == 0)
                    list.Add(s); // keep original as single element if no separators
                return list;
            }

            // Any other token: try to get raw text
            using (var elemDoc = System.Text.Json.JsonDocument.ParseValue(ref reader))
            {
                var raw = elemDoc.RootElement.ToString();
                return string.IsNullOrWhiteSpace(raw) ? new List<string>() : new List<string> { raw };
            }
        }

        public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var s in value ?? new List<string>())
            {
                writer.WriteStringValue(s);
            }
            writer.WriteEndArray();
        }
    }


    public class AnalysisReport
    {
        [JsonPropertyName("summary")]
        public string? Summary { get; set; }

        [JsonPropertyName("key_topics_with_timestamps")]
        public List<KeyTopic> KeyTopicsWithTimestamps { get; set; } = new();

        [JsonPropertyName("emotion_analysis")]
        public EmotionAnalysis? EmotionAnalysis { get; set; }

        [JsonPropertyName("client_analysis")]
        public ClientAnalysis? ClientAnalysis { get; set; }

        [JsonPropertyName("session_analysis")]
        public SessionAnalysis? SessionAnalysis { get; set; }

        [JsonPropertyName("therapist_analysis")]
        public TherapistAnalysis? TherapistAnalysis { get; set; }

    [JsonPropertyName("speech_balance_ratio")]
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleDoubleConverter))]
    public double SpeechBalanceRatio { get; set; }
    }


    public class KeyTopic
    {
        [JsonPropertyName("timestamp")]
        public string Timestamp { get; set; } = string.Empty;

        [JsonPropertyName("topic")]
        public string Topic { get; set; } = string.Empty;
    }


    public class EmotionAnalysis
    {
        [JsonPropertyName("interpretation")]
        public string Interpretation { get; set; } = string.Empty;

        [JsonPropertyName("chart_data")]
        public ChartData ChartData { get; set; } = new();
    }


    public class ChartData
    {
    [JsonPropertyName("segments")]
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
    public List<string> Segments { get; set; } = new();

        [JsonPropertyName("fear_anxiety")]
        public List<double> FearAnxiety { get; set; } = new();

        [JsonPropertyName("shame")]
        public List<double> Shame { get; set; } = new();

        [JsonPropertyName("anger")]
        public List<double> Anger { get; set; } = new();

        [JsonPropertyName("joy_interest")]
        public List<double> JoyInterest { get; set; } = new();
    }


    public class ClientAnalysis
    {
    [JsonPropertyName("active_schemas")]
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
    public List<string> ActiveSchemas { get; set; } = new();

    [JsonPropertyName("modes")]
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
    public List<string> Modes { get; set; } = new();

    [JsonPropertyName("coping_strategies")]
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
    public List<string> CopingStrategies { get; set; } = new();
    }


    public class SessionAnalysis
    {
    [JsonPropertyName("therapist_techniques")]
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
    public List<string> TherapistTechniques { get; set; } = new();

        [JsonPropertyName("working_alliance")]
        public string WorkingAlliance { get; set; } = string.Empty;

        [JsonPropertyName("homework")]
        public string Homework { get; set; } = string.Empty;
    }


    public class TherapistAnalysis
    {
    [JsonPropertyName("strengths")]
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
    public List<string> Strengths { get; set; } = new();

    [JsonPropertyName("growth_areas")]
    [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
    public List<string> GrowthAreas { get; set; } = new();

        [JsonPropertyName("therapist_schemas_and_modes")]
        public string TherapistSchemasAndModes { get; set; } = string.Empty;
    }

    public sealed class FlexibleDoubleConverter : System.Text.Json.Serialization.JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            try
            {
                if (reader.TokenType == JsonTokenType.Number)
                {
                    if (reader.TryGetDouble(out var d)) return Clamp01(d);
                }
                else if (reader.TokenType == JsonTokenType.String)
                {
                    var s = reader.GetString();
                    if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
                        return Clamp01(d);
                }
            }
            catch { }
            return 0.5; 
        }

        public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
        {
            writer.WriteNumberValue(Clamp01(value));
        }

        private static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);
    }


    [Table("transcriptions")]
    public class TranscriptionWithReport : BaseModel
    {
        [PrimaryKey("id")]
        public Guid Id { get; set; }

        [Column("analysis_report_json")]
        [JsonPropertyName("analysis_report_json")]
        public AnalysisReport AnalysisReportJson { get; set; } = new();
    }

    [Table("messages")]
    public class ChatMessageDto : BaseModel
    {
        [PrimaryKey("id", false)] 
        public Guid Id { get; set; }

        [Column("transcription_id")]
        public Guid TranscriptionId { get; set; }

        [Column("role")]
        public string Role { get; set; } = string.Empty;

        [Column("content")]
        public string Content { get; set; } = string.Empty;

        [Column("created_at")]
        [JsonProperty("created_at")] 
        public DateTime CreatedAt { get; set; }
    }

    
    


    public partial class SessionReportView : System.Windows.Controls.UserControl
    {
        private bool _hasRealAnalytics = false;
        private string _sessionId;
        private bool _isChatOpen = false;
    private readonly Dictionary<int, FrameworkElement> _bubbleByIndex = new();

        

        public class ChatMessage : INotifyPropertyChanged
        {
            private string _text = string.Empty;
            private bool _isThinking;

            public string Author { get; set; } = string.Empty;
            public System.Windows.HorizontalAlignment Alignment { get; set; }

            public string Text
            {
                get => _text;
                set
                {
                    if (_text != value)
                    {
                        _text = value;
                        OnPropertyChanged();
                    }
                }
            }

            public bool IsThinking
            {
                get => _isThinking;
                set
                {
                    if (_isThinking != value)
                    {
                        _isThinking = value;
                        OnPropertyChanged();
                    }
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
            protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        private readonly ObservableCollection<ChatMessage> _chatHistory = new();

        public SessionReportView(string sessionId, string transcriptPlainText)
        {
            InitializeComponent();
            _sessionId = sessionId;

            ChatHistoryItems.ItemsSource = _chatHistory;

            TextUploader.AnalysisCompleted += OnAnalysisCompleted;
            Services.RemoteLinkStore.Linked += OnRemoteLinked;
            ThemeManager.ThemeChanged += OnThemeChanged;
            this.Unloaded += (s, e) =>
            {
                TextUploader.AnalysisCompleted -= OnAnalysisCompleted;
                Services.RemoteLinkStore.Linked -= OnRemoteLinked;
                ThemeManager.ThemeChanged -= OnThemeChanged;
            };

            FillTranscript(transcriptPlainText);
            _ = LoadAndDisplayAnalyticsAsync(sessionId);

            _ = LoadChatHistoryAsync(sessionId); 
        }

        private void OnThemeChanged(Theme newTheme)
        {
            try
            {
                if (EmotionsPlot?.Model != null)
                {
                    ApplyPlotTheme(EmotionsPlot.Model);
                    EmotionsPlot.InvalidatePlot(true);
                }
                RefreshAnalysisTextBrushes();
            }
            catch { }
        }

        private void RefreshAnalysisTextBrushes()
        {
            try
            {
                void ApplyToPanel(System.Windows.Controls.Panel? panel)
                {
                    if (panel == null) return;
                    foreach (var child in GetDescendants(panel))
                    {
                        if (child is TextBlock tb)
                        {
                            if (tb.FontWeight != System.Windows.FontWeights.SemiBold && tb.FontWeight != System.Windows.FontWeights.Bold)
                            {
                                tb.SetResourceReference(TextBlock.ForegroundProperty, "AnalysisBodyTextBrush");
                            }
                        }
                    }
                }

                ApplyToPanel(ClientAnalysisPanel);
                ApplyToPanel(SessionAnalysisPanel);
                ApplyToPanel(TherapistAnalysisPanel);
            }
            catch { }
        }

        private static IEnumerable<DependencyObject> GetDescendants(DependencyObject root)
        {
            if (root == null) yield break;
            var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child == null) continue;
                yield return child;
                foreach (var d in GetDescendants(child))
                    yield return d;
            }
        }

        private void ToggleChatButton_Click(object sender, RoutedEventArgs e)
        {
            _isChatOpen = !_isChatOpen;

            var chatRow = LeftColumnGrid.RowDefinitions[2];

            if (_isChatOpen)
            {
                MinimizedChatBar.Visibility = Visibility.Collapsed;
                ChatPanel.Visibility = Visibility.Visible;
                ChatSplitter.Visibility = Visibility.Visible;

                chatRow.Height = new GridLength(300, GridUnitType.Pixel); 
                chatRow.MinHeight = 150;                                 
                chatRow.MaxHeight = 600;                                
            }
            else
            {
                ChatPanel.Visibility = Visibility.Collapsed;
                MinimizedChatBar.Visibility = Visibility.Visible;
                ChatSplitter.Visibility = Visibility.Collapsed;

                chatRow.Height = new GridLength(1, GridUnitType.Auto);
                chatRow.MinHeight = 0;
                chatRow.MaxHeight = double.PositiveInfinity; 
            }
        }

        private async Task LoadChatHistoryAsync(string sessionId)
        {
            try
            {
                if (!Guid.TryParse(sessionId, out var id)) return;

                var response = await App.Supabase.From<ChatMessageDto>()
                    .Select("role, content") 
                    .Filter("transcription_id", Postgrest.Constants.Operator.Equals, id.ToString())
                    .Order("created_at", Postgrest.Constants.Ordering.Ascending)
                    .Get();

                if (response?.Models != null)
                {
                    Dispatcher.Invoke(() =>
                    {
                        _chatHistory.Clear(); 
                        foreach (var msg in response.Models)
                        {
                            _chatHistory.Add(new ChatMessage
                            {
                                Author = msg.Role == "user" ? "Вы" : "Ассистент",
                                Text = msg.Content,
                                Alignment = msg.Role == "user"
                                    ? System.Windows.HorizontalAlignment.Right
                                    : System.Windows.HorizontalAlignment.Left
                            });
                        }
                        ChatScrollViewer.ScrollToEnd();
                    });
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to load chat history: {ex.Message}");
            }
        }

        


        private async Task LoadAndDisplayAnalyticsAsync(string sessionId)
        {
            var cachedReport = LoadRealAnalysisOrNull(sessionId);
            if (cachedReport != null)
            {
                BindReport(cachedReport);
                _hasRealAnalytics = true;
            }
            else
            {
                BeginLoadingPlaceholders();
                var fetchedReport = await TryFetchSupabaseAndBindAsync(sessionId);
                if (fetchedReport == null)
                {
                    _ = PollAnalyticsAsync(sessionId);
                    _ = StopSkeletonOnTimeoutAsync(TimeSpan.FromSeconds(20));
                }
            }
        }


        private AnalysisReport? LoadRealAnalysisOrNull(string sessionId)
        {
            try
            {
                var remote = Services.RemoteLinkStore.Load(sessionId);
                var idToLoad = !string.IsNullOrWhiteSpace(remote) ? remote : sessionId;

                string? jsonFromCache = Services.AnalysisStore.Load(idToLoad);
                if (string.IsNullOrWhiteSpace(jsonFromCache)) return null;

                using var doc = JsonDocument.Parse(jsonFromCache);
                if (doc.RootElement.TryGetProperty("success", out _)) return null;

                var opts1 = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                opts1.Converters.Add(new FlexibleStringListConverter());
                return System.Text.Json.JsonSerializer.Deserialize<AnalysisReport>(jsonFromCache, opts1);
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to load/parse cached analysis for {sessionId}: {ex.Message}");
                return null;
            }
        }

        [Table("transcriptions")]
        public class TranscriptionWithRawJson : BaseModel
        {
            [PrimaryKey("id")]
            public Guid Id { get; set; }

            [Column("analysis_report_json")]
            [JsonPropertyName("analysis_report_json")]
            public Newtonsoft.Json.Linq.JToken? AnalysisReportJson { get; set; }
        }

        private async Task<AnalysisReport?> TryFetchSupabaseAndBindAsync(string sessionId)
        {
            try
            {
                if (!Guid.TryParse(sessionId, out var id)) return null;

                var response = await App.Supabase.From<TranscriptionWithRawJson>()
                    .Select("id, analysis_report_json")
                    .Filter("id", Postgrest.Constants.Operator.Equals, id.ToString())
                    .Single();

                if (response != null)
                {
                    string rawJsonFromDb = response.AnalysisReportJson?.ToString(Newtonsoft.Json.Formatting.None) ?? string.Empty;

                    Debug.WriteLine("--- RAW JSON FROM SUPABASE ---");
                    Debug.WriteLine(rawJsonFromDb);
                    Debug.WriteLine("--- END OF RAW JSON ---");

                    var opts2 = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    opts2.Converters.Add(new FlexibleStringListConverter());
                    var report = System.Text.Json.JsonSerializer.Deserialize<AnalysisReport>(rawJsonFromDb, opts2);

                    if (report != null)
                    {
                        AnalysisStore.Save(sessionId, rawJsonFromDb);
                        _hasRealAnalytics = true;
                        Dispatcher.Invoke(() => BindReport(report));
                        return report;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"!!! ОШИБКА в TryFetchSupabaseAndBindAsync: {ex.Message}");
                Debug.WriteLine(ex.StackTrace);
            }
            return null;
        }





        private void BindReport(AnalysisReport report)
        {
            BindSummary(report.Summary ?? string.Empty);
            BindKeyTopics(report.KeyTopicsWithTimestamps ?? new List<KeyTopic>());
            BindEmotionAnalysis(report.EmotionAnalysis);
            BindClientAnalysis(report.ClientAnalysis);
            BindSessionAnalysis(report.SessionAnalysis);
            BindTherapistAnalysis(report.TherapistAnalysis);
            BindSpeechBalance(report.SpeechBalanceRatio);
            EndLoadingPlaceholders();
        }



        private void BindSummary(string summary)
        {
            SummaryText.Text = string.IsNullOrWhiteSpace(summary) ? "Резюме не было сгенерировано." : summary;
        }

        private void BindKeyTopics(List<KeyTopic> topics)
        {
            if (topics != null && topics.Any())
            {
                KeyTopicsList.Visibility = Visibility.Visible;
                NoKeyTopicsText.Visibility = Visibility.Collapsed;
                KeyTopicsList.ItemsSource = topics;
            }
            else
            {
                KeyTopicsList.Visibility = Visibility.Collapsed;
                NoKeyTopicsText.Visibility = Visibility.Visible;
                KeyTopicsList.ItemsSource = null;
            }
        }


        private void BindEmotionAnalysis(EmotionAnalysis? analysis)
        {
            EmotionInterpretationText.Text = string.IsNullOrWhiteSpace(analysis?.Interpretation)
                ? "Интерпретация динамики эмоций отсутствует."
                : analysis.Interpretation;

            if (analysis?.ChartData?.Segments != null && analysis.ChartData.Segments.Any())
            {
                EmotionsPlot.Visibility = Visibility.Visible;
                NoChartDataText.Visibility = Visibility.Collapsed;
                BuildEmotionsChart(analysis.ChartData);
            }
            else
            {
                EmotionsPlot.Visibility = Visibility.Collapsed;
                NoChartDataText.Visibility = Visibility.Visible;
                EmotionsPlot.Model = null;
            }
        }


        private void BindClientAnalysis(ClientAnalysis? analysis)
        {
            ClientAnalysisPanel.Children.Clear();
            if (analysis == null) return;

            AddListToPanel(ClientAnalysisPanel, "Активные схемы:", analysis.ActiveSchemas);
            AddListToPanel(ClientAnalysisPanel, "Режимы:", analysis.Modes);
            AddListToPanel(ClientAnalysisPanel, "Копинг-стратегии:", analysis.CopingStrategies);
        }

        private void BindSessionAnalysis(SessionAnalysis? analysis)
        {
            SessionAnalysisPanel.Children.Clear();
            if (analysis == null) return;

            AddListToPanel(SessionAnalysisPanel, "Техники терапевта:", analysis.TherapistTechniques);
            AddSingleValueToPanel(SessionAnalysisPanel, "Рабочий альянс:", analysis.WorkingAlliance);
            AddSingleValueToPanel(SessionAnalysisPanel, "Домашнее задание:", analysis.Homework);
        }

        private void BindTherapistAnalysis(TherapistAnalysis? analysis)
        {
            TherapistAnalysisPanel.Children.Clear();
            if (analysis == null) return;

            AddListToPanel(TherapistAnalysisPanel, "Сильные стороны:", analysis.Strengths);
            AddListToPanel(TherapistAnalysisPanel, "Зоны роста:", analysis.GrowthAreas);
            AddSingleValueToPanel(TherapistAnalysisPanel, "Схемы/режимы терапевта:", analysis.TherapistSchemasAndModes);
        }

        private void BindSpeechBalance(double clientSpeechRatio)
        {
            double therapistSpeechRatio = 1.0 - clientSpeechRatio;

            ClientSpeechColumn.Width = new GridLength(clientSpeechRatio, GridUnitType.Star);
            TherapistSpeechColumn.Width = new GridLength(therapistSpeechRatio, GridUnitType.Star);

            ClientSpeechText.Text = $"{clientSpeechRatio:P0}";
            TherapistSpeechText.Text = $"{therapistSpeechRatio:P0}";
        }

        private void AddListToPanel(System.Windows.Controls.Panel panel, string title, List<string>? items)
        {
            if (items == null || items.Count == 0 || items.All(string.IsNullOrWhiteSpace)) return;

            panel.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("SubHeaderStyle") });
            foreach (var item in items.Where(i => !string.IsNullOrWhiteSpace(i)))
            {
                var sp = new DockPanel { Margin = new Thickness(12, 0, 0, 4) };

                var bullet = new TextBlock { Text = "•", Margin = new Thickness(0, 0, 8, 0) };
                bullet.SetResourceReference(TextBlock.ForegroundProperty, "AnalysisBodyTextBrush");
                sp.Children.Add(bullet);

                var content = new TextBlock { Text = item, TextWrapping = TextWrapping.Wrap };
                content.SetResourceReference(TextBlock.ForegroundProperty, "AnalysisBodyTextBrush");
                sp.Children.Add(content);

                panel.Children.Add(sp);
            }
        }

        private void AddSingleValueToPanel(System.Windows.Controls.Panel panel, string title, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;

            panel.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("SubHeaderStyle") });
            var textBlock = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 0, 4) };
            textBlock.SetResourceReference(TextBlock.ForegroundProperty, "AnalysisBodyTextBrush");
            panel.Children.Add(textBlock);
        }



        private void BuildEmotionsChart(ChartData chartData)
        {
            if (chartData?.Segments == null || !chartData.Segments.Any())
            {
                EmotionsPlot.Visibility = Visibility.Collapsed;
                EmotionsPlot.Model = null;
                return;
            }

            EmotionsPlot.Visibility = Visibility.Visible;

            var model = new PlotModel { PlotMargins = new OxyThickness(56, 16, 24, double.NaN) };

            var categoryAxis = new CategoryAxis
            {
                Position = AxisPosition.Bottom,
                Angle = -35,
                IsZoomEnabled = false,
                IsPanEnabled = false,
                AxisTickToLabelDistance = 12,
                FontSize = 12,
            };

            foreach (var segment in chartData.Segments)
            {
                categoryAxis.Labels.Add(segment);
            }

            model.Axes.Add(categoryAxis);

            model.Axes.Add(new LinearAxis
            {
                Position = AxisPosition.Left,
                Minimum = 0,
                Maximum = 10,
                Title = "Интенсивность",
                IsZoomEnabled = false,
                IsPanEnabled = false
            });

            void AddStyledSeries(string title, List<double>? data, OxyColor color)
            {
                if (data == null || !data.Any()) return;
                var series = new LineSeries
                {
                    Title = title,
                    Color = color,
                    StrokeThickness = 2.5,
                    MarkerType = MarkerType.Circle,
                    MarkerSize = 4,
                    MarkerFill = color,
                    MarkerStroke = OxyColors.White,
                    MarkerStrokeThickness = 1,
                    TrackerFormatString = "{0}\n{2}: {4:0.0}"
                };
                int pointsCount = Math.Min(chartData.Segments.Count, data.Count);
                for (int i = 0; i < pointsCount; i++)
                {
                    series.Points.Add(new DataPoint(i, data[i]));
                }
                model.Series.Add(series);
            }

            AddStyledSeries("Страх/Тревога", chartData.FearAnxiety, OxyColor.FromRgb(255, 183, 77));
            AddStyledSeries("Стыд", chartData.Shame, OxyColor.FromRgb(229, 115, 115));
            AddStyledSeries("Злость", chartData.Anger, OxyColor.FromRgb(220, 53, 69));
            AddStyledSeries("Радость/Интерес", chartData.JoyInterest, OxyColor.FromRgb(66, 165, 245));

            ApplyPlotTheme(model);
            EmotionsPlot.Model = model;
        }



        private void ApplyPlotTheme(PlotModel model)
        {
            try
            {
                // Resolve theme brushes
                var borderBrush = (SolidColorBrush)(TryFindResource("BorderColor") ?? TryFindResource("MaterialDesignDivider") ?? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x42,0x42,0x42)));
                // Use actual theme keys present in App/Themes
                var cardBgBrush = (SolidColorBrush)(TryFindResource("CardBackground") ?? new SolidColorBrush(System.Windows.Media.Colors.White));
                var appBgBrush = (SolidColorBrush)(TryFindResource("AppBackground") ?? new SolidColorBrush(System.Windows.Media.Colors.White));

                var border = borderBrush.Color;
                // Compute effective background (BackgroundSecondary over BackgroundColor)
                static System.Windows.Media.Color Blend(System.Windows.Media.Color fg, System.Windows.Media.Color bg)
                {
                    double a = fg.A / 255.0;
                    double r = fg.R * a + bg.R * (1 - a);
                    double g = fg.G * a + bg.G * (1 - a);
                    double b = fg.B * a + bg.B * (1 - a);
                    return System.Windows.Media.Color.FromRgb((byte)r, (byte)g, (byte)b);
                }
                // Effective background of the chart region (PlotView sits over card background)
                var background = Blend(cardBgBrush.Color, appBgBrush.Color);

                // Choose a contrasting text color based solely on background luminance
                static double RelLum(System.Windows.Media.Color c)
                {
                    double srgb(double ch)
                    {
                        double cs = ch / 255.0;
                        return cs <= 0.03928 ? cs / 12.92 : Math.Pow((cs + 0.055) / 1.055, 2.4);
                    }
                    var r = srgb(c.R); var g = srgb(c.G); var b = srgb(c.B);
                    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
                }

                bool bgIsLight = RelLum(background) >= 0.5;
                // Use slightly softer white for dark backgrounds to match TextPrimary in DarkTheme
                var textColor = bgIsLight ? System.Windows.Media.Colors.Black : ((SolidColorBrush)(TryFindResource("TextPrimary") ?? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0xF5, 0xF5)))).Color;

                OxyColor ToOxy(System.Windows.Media.Color c) => OxyColor.FromArgb(c.A, c.R, c.G, c.B);

                model.TextColor = ToOxy(textColor);
                model.PlotAreaBorderColor = ToOxy(border);
                model.Background = OxyColors.Transparent;

                if (model.Legends.Count > 0)
                {
                    var legend = model.Legends[0];
                    legend.LegendTextColor = ToOxy(textColor);
                    legend.LegendTitleColor = ToOxy(textColor);
                }

                foreach (var axis in model.Axes)
                {
                    axis.AxislineColor = ToOxy(border);
                    axis.MajorGridlineColor = OxyColor.FromArgb(64, border.R, border.G, border.B);
                    axis.MinorGridlineColor = OxyColor.FromArgb(32, border.R, border.G, border.B);
                    axis.TextColor = ToOxy(textColor);
                    axis.TitleColor = ToOxy(textColor);
                    axis.TicklineColor = ToOxy(border);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error applying plot theme: {ex.Message}");
            }
        }




        #endregion

        #region Event Handlers & Placeholders

        private void OnAnalysisCompleted()
        {
            Logger.Info($"OnAnalysisCompleted triggered for session {_sessionId}");
            _ = PollAnalyticsAsync(_sessionId, isUrgent: true);
        }

        private void OnRemoteLinked(string localId, string remoteId)
        {
            if (string.Equals(localId, _sessionId, StringComparison.OrdinalIgnoreCase))
            {
                Logger.Info($"Session {_sessionId} linked to remote {remoteId}. Reloading...");
                _sessionId = remoteId;
                Dispatcher.Invoke(() =>
                {
                    var text = DialogueStore.Load(remoteId) ?? string.Empty;
                    var cleanText = DialogueFormatter.RemoveLineNumbers(text);
                    FillTranscript(cleanText);
                    _ = LoadAndDisplayAnalyticsAsync(remoteId);
                });
            }
        }

        private async Task PollAnalyticsAsync(string sessionId, bool isUrgent = false)
        {
            var attempts = isUrgent ? 5 : 12;
            var delay = isUrgent ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(5);
            for (int i = 0; i < attempts; i++)
            {
                if (_hasRealAnalytics) break;
                await Task.Delay(delay);
                if (_hasRealAnalytics) break;
                var report = await TryFetchSupabaseAndBindAsync(sessionId);
                if (report != null) break;
            }
        }

        private void BeginLoadingPlaceholders()
        {
            var dp = this.FindName("DetailsPanel") as System.Windows.FrameworkElement;
            if (dp != null)
            {
                dp.Opacity = 0.3;
                dp.IsHitTestVisible = false;
            }
        }

        private void EndLoadingPlaceholders()
        {
            var dp = this.FindName("DetailsPanel") as System.Windows.FrameworkElement;
            if (dp != null)
            {
                dp.Opacity = 1.0;
                dp.IsHitTestVisible = true;
            }
        }

        private async Task StopSkeletonOnTimeoutAsync(TimeSpan timeout)
        {
            await Task.Delay(timeout);
            if (!_hasRealAnalytics)
            {
                Dispatcher.Invoke(() =>
                {
                    EndLoadingPlaceholders();
                });
            }
        }



        private async void QuestionTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                e.Handled = true; 
                await SendQuestionAsync();
            }
        }


        private async void SendQuestionButton_Click(object sender, RoutedEventArgs e)
        {
            await SendQuestionAsync();
        }



        private async Task SendQuestionAsync()
        {
            var questionText = QuestionTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(questionText)) return;

            SendQuestionButton.IsEnabled = false;
            QuestionTextBox.IsEnabled = false;
            QuestionTextBox.Text = "";

            _chatHistory.Add(new ChatMessage { Author = "Вы", Text = questionText, Alignment = System.Windows.HorizontalAlignment.Right });
            ChatScrollViewer.ScrollToEnd();

            var thinkingMessage = new ChatMessage { Author = "Ассистент", IsThinking = true, Alignment = System.Windows.HorizontalAlignment.Left };
            _chatHistory.Add(thinkingMessage);
            ChatScrollViewer.ScrollToEnd();

            try
            {
                var botAnswer = await ChatService.AskAboutAnalysisAsync(_sessionId, questionText);
                thinkingMessage.Text = botAnswer ?? "Не удалось получить ответ.";
            }
            catch (Exception ex)
            {
                thinkingMessage.Text = $"Не удалось связаться с ассистентом: {ex.Message}";
                Logger.Error($"Chatbot error: {ex}");
            }
            finally
            {
                thinkingMessage.IsThinking = false;

                QuestionTextBox.IsEnabled = true;
                SendQuestionButton.IsEnabled = true;
                QuestionTextBox.Focus();
            }
        }



        private void FillTranscript(string text)
        {
            if (TranscriptPanel == null) return;
            TranscriptPanel.Children.Clear();
            _bubbleByIndex.Clear();

            var segs = Services.SegmentsStore.Load(_sessionId);
            var aliasToOriginal = Services.MappingStore.Load(_sessionId);

            if (segs != null && segs.Count > 0)
            {
                for (int i = 0; i < segs.Count; i++)
                {
                    var s = segs[i];
                    var border = new Border
                    {
                        Margin = new Thickness(0, 0, 0, 8),
                        Padding = new Thickness(12),
                        CornerRadius = new CornerRadius(8)
                    };
                    var isTherapistSeg = string.Equals(s.Speaker, "therapist", StringComparison.OrdinalIgnoreCase);
                    border.SetResourceReference(Border.BackgroundProperty, isTherapistSeg ? "ChatTherapistBackgroundBrush" : "ChatClientBackgroundBrush");

                    var stackPanel = new StackPanel();

                    var header = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
                    var startSec = double.IsNaN(s.Start) || s.Start < 0 ? 0 : s.Start;
                    var tsText = new TextBlock { Text = $"[{TimeSpan.FromSeconds(Math.Max(0, startSec)):mm\\:ss}]", FontSize = 11, FontWeight = System.Windows.FontWeights.SemiBold, Margin = new Thickness(0, 0, 6, 0) };
                    var icon = new PackIcon { Kind = isTherapistSeg ? PackIconKind.AccountTie : PackIconKind.Account, Width = 12, Height = 12, Margin = new Thickness(0, 0, 4, 0) };
                    var roleText = new TextBlock { Text = (isTherapistSeg ? "Терапевт" : "Клиент"), FontSize = 11, FontWeight = System.Windows.FontWeights.SemiBold };

                    tsText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                    icon.SetResourceReference(PackIcon.ForegroundProperty, isTherapistSeg ? "ChatTherapistAccentBrush" : "ChatClientAccentBrush");
                    roleText.SetResourceReference(TextBlock.ForegroundProperty, isTherapistSeg ? "ChatTherapistAccentBrush" : "ChatClientAccentBrush");

                    header.Children.Add(tsText);
                    header.Children.Add(icon);
                    header.Children.Add(roleText);

                    var messageText = new TextBlock
                    {
                        Text = CleanupSpeakerPrefixes(Services.MappingUtils.ApplyReverseMapping(s.Text ?? string.Empty, aliasToOriginal)),
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 20
                    };
                    messageText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

                    stackPanel.Children.Add(header);
                    stackPanel.Children.Add(messageText);
                    border.Child = stackPanel;
                    TranscriptPanel.Children.Add(border);

                    _bubbleByIndex[i] = border;
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(text)) return;

                var mapping = MappingStore.Load(_sessionId);
                var mappedText = MappingUtils.ApplyReverseMapping(text, mapping);

                var lines = mappedText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                bool toggleTherapist = true;

                int idx = 0;
                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    var trimmed = line.Trim();
                    var lower = trimmed.ToLowerInvariant();
                    bool hasPrefix = false;
                    bool isTherapist = false;

                    if (lower.StartsWith("therapist:") || lower.StartsWith("терапевт:")) { isTherapist = true; hasPrefix = true; }
                    else if (lower.StartsWith("client:") || lower.StartsWith("клиент:")) { isTherapist = false; hasPrefix = true; }
                    else { isTherapist = toggleTherapist; }

                    var border = new Border { Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(12), CornerRadius = new CornerRadius(8) };
                    border.SetResourceReference(Border.BackgroundProperty, isTherapist ? "ChatTherapistBackgroundBrush" : "ChatClientBackgroundBrush");

                    var stackPanel = new StackPanel();
                    var speakerLabel = new TextBlock { Text = isTherapist ? "Терапевт" : "Клиент", FontSize = 11, FontWeight = System.Windows.FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) };
                    speakerLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

                    var messageText = new TextBlock { Text = CleanupSpeakerPrefixes(trimmed), TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
                    messageText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

                    stackPanel.Children.Add(speakerLabel);
                    stackPanel.Children.Add(messageText);
                    border.Child = stackPanel;
                    TranscriptPanel.Children.Add(border);

                    _bubbleByIndex[idx++] = border;

                    if (!hasPrefix) toggleTherapist = !toggleTherapist;
                }
            }
        }

        private void KeyTopicItem_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            try
            {
                int? index = null;

                if (sender is FrameworkElement fe && fe.DataContext is KeyTopic kt)
                {
                    var tsRaw = (kt.Timestamp ?? string.Empty).Trim();
                    var mRange = System.Text.RegularExpressions.Regex.Match(tsRaw, "\\[(\\d+)\\]");
                    if (mRange.Success && int.TryParse(mRange.Groups[1].Value, out var tsNum)) index = tsNum;
                    else if (int.TryParse(tsRaw, out var parsedTs)) index = parsedTs;

                    if (index == null && !string.IsNullOrWhiteSpace(kt.Topic))
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(kt.Topic, "^\\[(\\d+)\\]");
                        if (m.Success && int.TryParse(m.Groups[1].Value, out var idx))
                            index = idx;
                    }
                }

                if (index == null) return;
                if (!_bubbleByIndex.TryGetValue(index.Value, out var bubble)) return;

                HighlightAndScrollTo(bubble);
            }
            catch { }
        }

        private void HighlightAndScrollTo(FrameworkElement target)
        {
            try
            {
                foreach (var kv in _bubbleByIndex)
                {
                    if (kv.Value is Border b)
                    {
                        b.BorderThickness = new Thickness(0);
                        b.ClearValue(Border.BorderBrushProperty);
                    }
                }

                if (target is Border tb)
                {
                    tb.BorderThickness = new Thickness(2);
                    tb.BorderBrush = (System.Windows.Media.Brush)FindResource("AccentColorBrush");
                }

                target.BringIntoView();
            }
            catch { }
        }

        private static string CleanupSpeakerPrefixes(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;
            var t = raw.Trim();
            var lowered = t.ToLowerInvariant();
            if (lowered.StartsWith("therapist:") || lowered.StartsWith("терапевт:"))
                t = t.Substring(t.IndexOf(':') + 1).Trim();
            else if (lowered.StartsWith("client:") || lowered.StartsWith("клиент:"))
                t = t.Substring(t.IndexOf(':') + 1).Trim();
            if (t.Length >= 2 && ((t.StartsWith("\"") && t.EndsWith("\"")) || (t.StartsWith("“") && t.EndsWith("”"))))
                t = t.Substring(1, t.Length - 2);
            return t;
        }

        #endregion
    }

    static class VisualTreeHelperExtensions
    {
        public static T? FindAncestor<T>(this DependencyObject current) where T : DependencyObject
        {
            while (current != null)
            {
                if (current is T t)
                    return t;
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            return null;
        }
    }
}