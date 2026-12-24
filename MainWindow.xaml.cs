using NAudio.Wave;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp
{
    public partial class MainWindow : Window
    {
        private const string AllClientsId = "ALL_CLIENTS";
        private static readonly Client AllClients = new()
        {
            Id = AllClientsId,
            Name = "Все клиенты",
            Description = "Просмотр всех сессий (запись недоступна)",
            IsActive = true
        };

        private readonly RecordingController _recording = new(
            () => new DualTrackRecorder(),
            async audio => (await UploadOrchestrator.ProcessAndUploadAsync(audio)).Id);
        private readonly Icon _defaultIcon = (Icon)SystemIcons.Application.Clone();
        private readonly Icon _recordingIcon = (Icon)SystemIcons.Information.Clone();
        private readonly NotifyIcon _trayIcon;
        private GlobalHotkey? _hotkey;
        private RecordingIndicatorWindow? _indicatorWindow;
        private CombinedCallDetector? _callDetector;
        private string? _awaitedSessionId;
        private bool _updatingClients;
        private bool _shutdown;

        public MainWindow()
        {
            InitializeComponent();
            VersionText.Text = "v" + Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
            _trayIcon = new NotifyIcon { Icon = _defaultIcon, Text = "Audio Recorder" };
            _trayIcon.MouseClick += TrayIcon_MouseClick;
            _recording.Changed += ShowRecordingState;
            _recording.Interrupted += error => Dispatcher.InvokeAsync(() => OnRecordingInterrupted(error));
            ShowRecordingState();
            Loaded += MainWindow_Loaded;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Loaded -= MainWindow_Loaded;
            _trayIcon.Visible = true;
            CheckMicrophonePermission();
            AppSettings.HotkeyChanged += SetHotkey;
            TextUploader.AnalysisCompleted += OnAnalysisCompleted;
            TextUploader.AnalysisFailed += OnAnalysisFailed;
            SessionStore.SessionsChanged += OnSessionsChanged;
            ApplyAutoRecordSetting();

            await CurrentClientService.LoadSelectedClientAsync();
            CurrentClientService.CurrentClient ??= (await ClientStore.LoadAllAsync()).FirstOrDefault();
            CurrentClientService.CurrentClientChanged += OnCurrentClientChanged;
            ClientStore.ClientsChanged += OnClientsChanged;
            await LoadClientsAsync();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hotkey = new GlobalHotkey(new WindowInteropHelper(this).Handle, () => RecordMenuItem_Click(this, new RoutedEventArgs()));
            SetHotkey(AppSettings.Current.Hotkey);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_shutdown)
            {
                e.Cancel = true;
                Hide();
            }

            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            AppSettings.HotkeyChanged -= SetHotkey;
            TextUploader.AnalysisCompleted -= OnAnalysisCompleted;
            TextUploader.AnalysisFailed -= OnAnalysisFailed;
            SessionStore.SessionsChanged -= OnSessionsChanged;
            CurrentClientService.CurrentClientChanged -= OnCurrentClientChanged;
            ClientStore.ClientsChanged -= OnClientsChanged;
            _callDetector?.Dispose();
            _hotkey?.Dispose();
            _trayIcon.Dispose();
            base.OnClosed(e);
        }

        private void SetHotkey(HotkeySettings hotkey)
        {
            if (_hotkey?.Set(hotkey) == false)
                new NotificationWindow("Горячая клавиша занята другой программой.").Show();
        }

        private void CheckMicrophonePermission()
        {
            if (WaveInEvent.DeviceCount < 1)
            {
                ShowPermissionDialogAndShutdown("Для работы приложению требуется доступ к микрофону, но он отключен в системных настройках Windows.", null);
                return;
            }

            try
            {
                using var waveIn = new WaveInEvent
                {
                    DeviceNumber = 0
                };
                waveIn.StartRecording();
                waveIn.StopRecording();
            }
            catch (Exception ex)
            {
                ShowPermissionDialogAndShutdown("При попытке инициализировать микрофон произошла ошибка. Это может быть связано с правами доступа или проблемой с драйвером.", ex.Message);
            }
        }

        private void ShowPermissionDialogAndShutdown(string message, string? systemError)
        {
            var dialog = new PermissionDialog(message, systemError ?? "");
            dialog.ShowDialog();
            System.Windows.Application.Current.Shutdown();
        }

        // Recording

        private async void RecordMenuItem_Click(object sender, RoutedEventArgs e) => await ToggleRecordingAsync();

        public async Task ToggleRecordingAsync()
        {
            if (_recording.IsRecording)
                await StopRecordingAsync();
            else if (IsRealClient(CurrentClientService.CurrentClient) || new ClientSelectionWindow().ShowDialog() == true)
                await StartRecordingAsync();
        }

        private static bool IsRealClient(Client? client) => client != null && client.Id != AllClientsId;

        private async Task StartRecordingAsync()
        {
            if (CurrentClientService.CurrentClient is not { } client)
                return;
            try
            {
                await _recording.StartAsync(client);
                new NotificationWindow("Транскрибация началась...").Show();
            }
            catch (Exception ex)
            {
                Logger.Error($"Recording did not start: {ex}");
                new NotificationWindow($"Ошибка записи: {ex.Message}").Show();
            }
        }

        private async Task StopRecordingAsync()
        {
            try
            {
                if (await _recording.StopAsync() is not { } sessionId)
                    return;
                _awaitedSessionId = sessionId;
                CopyToClipboard(sessionId);
                new NotificationWindow($"Сессия сохранена локально. ID: {sessionId}").Show();
            }
            catch (Exception ex)
            {
                Logger.Error($"Recording was not processed: {ex}");
                new NotificationWindow($"Ошибка обработки: {ex.Message}").Show();
            }
        }

        private async Task OnRecordingInterrupted(Exception error)
        {
            if (!_recording.IsRecording)
                return;
            var saving = StopRecordingAsync();
            System.Windows.MessageBox.Show(
                $"Запись прервана: {error.Message}\n\nЗаписанная часть сохраняется. Проверьте микрофон и место на диске и начните запись снова.",
                "Запись остановлена", MessageBoxButton.OK, MessageBoxImage.Warning);
            await saving;
        }

        private static void CopyToClipboard(string text)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
            }
            catch (ExternalException ex)
            {
                Logger.Warn($"Another program holds the clipboard: {ex.Message}");
            }
        }

        private void ShowRecordingState()
        {
            var (brush, text) = _recording.Status switch
            {
                RecordingStatus.Recording => ("Recording", "Идёт запись"),
                RecordingStatus.Preparing => ("Processing", "Готовится к отправке"),
                RecordingStatus.WaitingForAnalysis => ("Processing", "Отправлено, ждём результат"),
                RecordingStatus.AnalysisReceived => ("Ready", "Анализ получен!"),
                _ => ("Ready", "Готов к записи")
            };
            RecordingStatusBorder.SetResourceReference(Border.BackgroundProperty, $"Status{brush}BackgroundBrush");
            RecordingStatusText.SetResourceReference(TextBlock.ForegroundProperty, $"Status{brush}ForegroundBrush");
            RecordingStatusDot.SetResourceReference(Border.BackgroundProperty, $"Status{brush}DotBrush");
            RecordingStatusText.Text = text;
            RecordButton.Content = _recording.IsRecording ? "Остановить транскрибацию" : "Начать транскрибацию";
            _trayIcon.Icon = _recording.IsRecording ? _recordingIcon : _defaultIcon;

            if (_recording.IsRecording && _indicatorWindow == null)
            {
                _callDetector?.Pause();
                _indicatorWindow = new RecordingIndicatorWindow(this);
                _indicatorWindow.Show();
            }
            else if (!_recording.IsRecording && _indicatorWindow != null)
            {
                _indicatorWindow.StopTimerAndClose();
                _indicatorWindow = null;
                _callDetector?.Start();
            }
        }

        private void OnAnalysisCompleted(string localId, string sessionId) => Dispatcher.InvokeAsync(async () =>
        {
            if (localId == _awaitedSessionId)
            {
                _awaitedSessionId = null;
                OpenSession(sessionId);
            }

            _recording.Show(RecordingStatus.AnalysisReceived);
            await Task.Delay(TimeSpan.FromSeconds(1));
            if (_recording.Status == RecordingStatus.AnalysisReceived)
                _recording.Show(RecordingStatus.Ready);
        });

        private void OnAnalysisFailed() => Dispatcher.InvokeAsync(() => _recording.Show(RecordingStatus.Ready));

        public void ApplyAutoRecordSetting()
        {
            if (!AppSettings.Current.AutoRecordOnCall)
            {
                _callDetector?.Dispose();
                _callDetector = null;
                return;
            }

            if (_callDetector == null)
            {
                _callDetector = new CombinedCallDetector();
                _callDetector.CallStarted += OnCallDetected;
            }

            if (!_recording.IsRecording)
                _callDetector.Start();
        }

        private void OnCallDetected() => Dispatcher.InvokeAsync(async () =>
        {
            if (_recording.IsRecording || System.Windows.Application.Current.Windows.OfType<ConfirmationWindow>().Any())
                return;
            var confirmation = new ConfirmationWindow();
            if (confirmation.ShowDialog() != true || !SelectClient(confirmation))
            {
                _callDetector?.IgnoreCurrentCall();
                return;
            }

            await StartRecordingAsync();
        });

        private bool SelectClient(ConfirmationWindow confirmation) =>
            IsRealClient(CurrentClientService.CurrentClient) || new ClientSelectionWindow
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = confirmation.WindowLeft,
                Top = confirmation.WindowTop
            }.ShowDialog() == true;

        // Sessions

        private void OnSessionsChanged() => Dispatcher.InvokeAsync(LoadSessions);

        private void LoadSessions()
        {
            IReadOnlyList<SessionStore.SessionMeta> sessions;
            try
            {
                sessions = SessionStore.LoadAll();
            }
            catch (Exception ex)
            {
                Logger.Error($"The session list cannot be read: {ex}");
                new NotificationWindow("Не удалось прочитать список сессий. Файл не изменён, подробности в журнале.").Show();
                return;
            }

            if (CurrentClientService.CurrentClient is { Id: not AllClientsId } client)
                sessions = sessions.Where(s => BelongsTo(s, client)).ToList();
            SessionsList.ItemsSource = sessions.Select(s => new SessionViewModel
            {
                Id = s.Id,
                Title = s.Title ?? DefaultTitle(s),
                CreatedAtLocal = s.CreatedAtUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),
                DurationSeconds = s.DurationSeconds
            }).ToList();
            ShowStatistics(sessions);
        }

        // Older sessions store the client's name instead of the id.
        private static bool BelongsTo(SessionStore.SessionMeta session, Client client) =>
            string.Equals(session.ClientId, client.Id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(session.ClientId, client.Name, StringComparison.OrdinalIgnoreCase);

        private static string DefaultTitle(SessionStore.SessionMeta session) =>
            $"Сессия {session.CreatedAtUtc.ToLocalTime():dd.MM.yyyy HH:mm}";

        private void ShowStatistics(IReadOnlyList<SessionStore.SessionMeta> sessions)
        {
            TotalSessionsText.Text = sessions.Count.ToString();
            TotalTimeText.Text = (string)new Converters.HumanDurationConverter().Convert(
                sessions.Sum(s => s.DurationSeconds), typeof(string), new object(), System.Globalization.CultureInfo.CurrentCulture);
            LastSessionText.Text = sessions.Count == 0 ? "—" : DaysAgo(sessions.Max(s => s.CreatedAtUtc).ToLocalTime());
        }

        private static string DaysAgo(DateTime local) => (DateTime.Today - local.Date).Days switch
        {
            <= 0 => "Сегодня",
            < 7 and var days => $"{days} дн. назад",
            _ => local.ToString("dd.MM.yyyy")
        };

        private void SessionsList_DoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedSession();

        private void SessionsList_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Right)
                e.Handled = OpenSelectedSession();
        }

        private bool OpenSelectedSession()
        {
            if (SessionsList.SelectedItem is not SessionViewModel session)
                return false;
            OpenSession(session.Id);
            return true;
        }

        private void SessionItemButton_Click(object sender, RoutedEventArgs e) =>
            OpenSession((string)((FrameworkElement)sender).Tag);

        private void OpenSession(string sessionId) =>
            OpenSessionReport(sessionId, DialogueFormatter.RemoveLineNumbers(DialogueStore.Load(sessionId) ?? string.Empty));

        public void OpenSessionReport(string sessionId, string transcriptText) =>
            ShowInMainArea(new SessionReportView(sessionId, transcriptText));

        private void AllSessionsButton_Click(object sender, RoutedEventArgs e) => ShowInMainArea(new SessionsCalendarView());

        internal void ShowInMainArea(object view)
        {
            ReportContentControl.Content = view;
            PlaceholderView.Visibility = Visibility.Collapsed;
            ReportView.Visibility = Visibility.Visible;
        }

        private void TitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var box = (System.Windows.Controls.TextBox)sender;
            if (box.Tag is string sessionId)
                SaveSessionTitle(sessionId, box.Text);
        }

        private void TitleTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            // Leaving the box saves the title.
            if (e.Key == Key.Enter)
                ((UIElement)sender).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        }

        private static void SaveSessionTitle(string sessionId, string text)
        {
            if (SessionStore.LoadAll().FirstOrDefault(s => s.Id == sessionId) is not { } session)
                return;
            var title = string.IsNullOrWhiteSpace(text) ? DefaultTitle(session) : text.Trim();
            if (title == session.Title)
                return;
            session.Title = title;
            SessionStore.AddOrUpdate(session);
        }

        // Clients

        private void OnClientsChanged() => Dispatcher.InvokeAsync(LoadClientsAsync);

        private async Task LoadClientsAsync()
        {
            List<Client> clients = [AllClients, .. await ClientStore.LoadAllAsync()];
            // Replacing the items clears the selection, which must not clear the current client.
            _updatingClients = true;
            ClientsComboBox.ItemsSource = clients;
            _updatingClients = false;
            var current = CurrentClientService.CurrentClient;
            OnCurrentClientChanged(clients.FirstOrDefault(c => c.Id == current?.Id) ?? AllClients);
        }

        private void OnCurrentClientChanged(Client? client) => Dispatcher.Invoke(() =>
        {
            NoClientText.Visibility = client == null ? Visibility.Visible : Visibility.Collapsed;
            ClientInfoHeader.Visibility = client == null ? Visibility.Collapsed : Visibility.Visible;
            CurrentClientDescription.Text = string.IsNullOrWhiteSpace(client?.Description) ? "Описание отсутствует" : client.Description;
            ClientsComboBox.SelectedItem = ClientsComboBox.Items.Cast<Client>().FirstOrDefault(c => c.Id == client?.Id);
            LoadSessions();
        });

        private void ClientsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_updatingClients)
                CurrentClientService.CurrentClient = (Client?)ClientsComboBox.SelectedItem;
        }

        private async void AddClient_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dialog = new Windows.Dialogs.AddClientWindow
                {
                    Owner = this
                };
                var result = dialog.ShowDialog();
                if (result == true && !string.IsNullOrWhiteSpace(dialog.ClientName))
                {
                    var clientName = dialog.ClientName!.Trim();
                    var clientDescription = string.IsNullOrWhiteSpace(dialog.ClientDescription) ? null : dialog.ClientDescription!.Trim();
                    var existingClients = await ClientStore.LoadAllAsync();
                    if (existingClients.Any(c => c.Name.Equals(clientName, StringComparison.OrdinalIgnoreCase)))
                    {
                        System.Windows.MessageBox.Show("Клиент с таким именем уже существует", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    var newClient = new Client
                    {
                        Name = clientName,
                        Description = clientDescription,
                        CreatedAtUtc = DateTime.UtcNow,
                        IsActive = true
                    };
                    await ClientStore.AddOrUpdateAsync(newClient);
                    CurrentClientService.CurrentClient = newClient;
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Ошибка добавления клиента: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ManageClients_Click(object sender, RoutedEventArgs e) =>
            new ClientManagementWindow { Owner = this }.ShowDialog();

        // Window

        private void TrayIcon_MouseClick(object? sender, System.Windows.Forms.MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                if (ContextMenu != null)
                {
                    ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                    ContextMenu.IsOpen = true;
                }
            }
            else if (e.Button == MouseButtons.Left)
            {
                RestoreWindow();
            }
        }

        private void RestoreWindowMenuItem_Click(object sender, RoutedEventArgs e) => RestoreWindow();

        private void RestoreWindow()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
        }

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Hide();

        private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void MaximizeRestoreButton_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void Settings_Click(object sender, RoutedEventArgs e) => new SettingsWindow().ShowDialog();

        private void OpenAdmin_Click(object sender, RoutedEventArgs e) => new AdminWindow().Show();

        private void ThemeToggle_Click(object sender, RoutedEventArgs e)
        {
            var currentTheme = AppSettings.Current.Theme;
            var newTheme = currentTheme == "Темная" ? "Светлая" : "Темная";
            AppSettings.Current.Theme = newTheme;
            AppSettings.Save();
            var theme = newTheme switch
            {
                "Темная" => Theme.Dark,
                "Системная" => Theme.System,
                _ => Theme.Light
            };
            ThemeManager.ApplyTheme(theme);
        }

        private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            _shutdown = true;
            System.Windows.Application.Current.Shutdown();
        }
    }
}
