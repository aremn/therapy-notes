using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp
{
    public partial class SessionsCalendarView : System.Windows.Controls.UserControl
    {
        private List<SessionStore.SessionMeta> _clientSessions = new List<SessionStore.SessionMeta>();
        private HashSet<DateTime> _sessionDates = new HashSet<DateTime>();

        public SessionsCalendarView()
        {
            InitializeComponent();
            this.Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            LoadAndFilterSessions();
            HighlightDaysWithSessions();
            CurrentClientService.CurrentClientChanged += OnCurrentClientChanged;
            this.Unloaded += (s, ev) => CurrentClientService.CurrentClientChanged -= OnCurrentClientChanged;
        }

        private void OnCurrentClientChanged(Models.Client? client)
        {
            LoadAndFilterSessions();
            HighlightDaysWithSessions();
            UpdateSessionListForSelectedDates();
        }
        
        private void LoadAndFilterSessions()
        {
            var allSessions = SessionStore.LoadAll();
            var currentClient = CurrentClientService.CurrentClient;

            if (currentClient != null && currentClient.Id != "ALL_CLIENTS")
            {
                _clientSessions = allSessions.Where(s =>
                    string.Equals(s.ClientId, currentClient.Id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(s.ClientId, currentClient.Name, StringComparison.OrdinalIgnoreCase)
                ).ToList();
            }
            else
            {
                _clientSessions = allSessions.ToList();
            }

            _sessionDates = _clientSessions.Select(s => s.CreatedAtUtc.ToLocalTime().Date).ToHashSet();
            TotalSessionsText.Text = _clientSessions.Count.ToString();
        }

        private void SessionsCalendar_SelectedDatesChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateSessionListForSelectedDates();
            HighlightDaysWithSessions(); 
        }

        private void UpdateSessionListForSelectedDates()
        {
            var calendar = SessionsCalendar;
            if (calendar.SelectedDates.Count == 0)
            {
                DaySessionsList.ItemsSource = null;
                NoSessionsText.Visibility = Visibility.Visible;
                SelectedDateText.Text = "Выберите дату";
                SelectedDateSessionsText.Text = "0";
                return;
            }

            var selectedDates = calendar.SelectedDates.Select(d => d.Date).ToList();
            var sessionsForDates = _clientSessions
                .Where(s => selectedDates.Contains(s.CreatedAtUtc.ToLocalTime().Date))
                .OrderByDescending(s => s.CreatedAtUtc)
                .Select(s => new SessionViewModel
                {
                    Id = s.Id,
                    Title = s.Title ?? $"Сессия {s.CreatedAtUtc.ToLocalTime():HH:mm}",
                    CreatedAtLocal = s.CreatedAtUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),
                    DurationSeconds = s.DurationSeconds
                })
                .ToList();
            
            DaySessionsList.ItemsSource = sessionsForDates;
            NoSessionsText.Visibility = sessionsForDates.Any() ? Visibility.Collapsed : Visibility.Visible;
            SelectedDateSessionsText.Text = sessionsForDates.Count.ToString();
            
            UpdateSelectedDateText(selectedDates);
        }
        
        private void UpdateSelectedDateText(List<DateTime> dates)
        {
            if (!dates.Any())
            {
                SelectedDateText.Text = "Выберите дату";
                return;
            }
            dates.Sort();
            if (dates.Count == 1)
            {
                SelectedDateText.Text = $"Сессии за {dates.First():dd MMMM yyyy}";
            }
            else
            {
                bool isConsecutive = true;
                for (int i = 1; i < dates.Count; i++)
                {
                    if (dates[i].Subtract(dates[i - 1]).Days != 1)
                    {
                        isConsecutive = false;
                        break;
                    }
                }
                if (isConsecutive)
                {
                    SelectedDateText.Text = $"Сессии с {dates.First():dd.MM.yy} по {dates.Last():dd.MM.yy}";
                }
                else
                {
                    SelectedDateText.Text = $"Выбрано дней: {dates.Count}";
                }
            }
        }

        private void Calendar_DisplayDateChanged(object? sender, CalendarDateChangedEventArgs? e)
        {
            Dispatcher.BeginInvoke(new Action(HighlightDaysWithSessions), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private void SessionsCalendar_Loaded(object sender, RoutedEventArgs e)
        {
            
            Calendar_DisplayDateChanged(sender, null); 
        }



        private void HighlightDaysWithSessions()
        {
            var calendar = SessionsCalendar;
            if (!calendar.IsLoaded) return;

            var dayButtons = FindVisualChildren<CalendarDayButton>(calendar);
            foreach (var button in dayButtons)
            {
                if (button.DataContext is DateTime date)
                {
                    bool hasSession = _sessionDates.Contains(date.Date);
                    CalendarExtensions.SetHasSession(button, hasSession);
                }
            }
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject? depObj) where T : DependencyObject
        {
            if (depObj == null) yield break;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)
            {
                DependencyObject? child = VisualTreeHelper.GetChild(depObj, i);
                if (child != null && child is T)
                {
                    yield return (T)child;
                }

                foreach (T childOfChild in FindVisualChildren<T>(child)) 
                {
                    yield return childOfChild;
                }
            }
        }

        
        private void OpenSessionById(string sessionId)
        {
            var transcript = DialogueStore.Load(sessionId) ?? string.Empty;
            var cleanTranscript = DialogueFormatter.RemoveLineNumbers(transcript);
            var mainWindow = Window.GetWindow(this) as MainWindow;
            mainWindow?.OpenSessionReport(sessionId, cleanTranscript);
        }
        
        private void DaySessionsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if ((sender as System.Windows.Controls.ListView)?.SelectedItem is SessionViewModel vm) OpenSessionById(vm.Id);
        }

        private void OpenSessionButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as System.Windows.Controls.Button)?.DataContext is SessionViewModel vm) OpenSessionById(vm.Id);
        }
        
        private void CalendarTitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.TextBox tb && tb.DataContext is SessionViewModel vm) SaveSessionTitle(vm.Id, tb.Text);
        }

        private void CalendarTitleTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is System.Windows.Controls.TextBox tb && tb.DataContext is SessionViewModel vm)
            {
                SaveSessionTitle(vm.Id, tb.Text);
                tb.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }
        }

        private void SaveSessionTitle(string sessionId, string newTitle)
        {
            var meta = SessionStore.LoadAll().FirstOrDefault(s => s.Id == sessionId);
            if (meta != null)
            {
                meta.Title = string.IsNullOrWhiteSpace(newTitle) ? $"Сессия {meta.CreatedAtUtc.ToLocalTime():HH:mm}" : newTitle.Trim();
                SessionStore.AddOrUpdate(meta);
                LoadAndFilterSessions();
                UpdateSessionListForSelectedDates();
            }
        }

        private void DaySessionsList_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Right)
            {
                if ((sender as System.Windows.Controls.ListView)?.SelectedItem is SessionViewModel vm)
                {
                    OpenSessionById(vm.Id);
                    e.Handled = true;
                }
            }
        }

        
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            var main = Window.GetWindow(this) as MainWindow;
            if (main != null)
            {
                try
                {
                    if (main.FindName("ContentView") is Grid contentView) contentView.Visibility = Visibility.Collapsed;
                    if (main.FindName("MainContentControl") is ContentControl cc) cc.Content = null;
                    if (main.FindName("PlaceholderView") is Grid placeholderView) placeholderView.Visibility = Visibility.Visible;
                }
                catch { }
            }
        }
    }
}