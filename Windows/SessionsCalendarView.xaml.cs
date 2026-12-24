using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp
{
    /// <summary>The sessions of the selected client by day.</summary>
    public partial class SessionsCalendarView : System.Windows.Controls.UserControl
    {
        private IReadOnlyList<SessionStore.SessionMeta> _sessions = [];

        public SessionsCalendarView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                CurrentClientService.CurrentClientChanged += OnCurrentClientChanged;
                SessionStore.SessionsChanged += OnSessionsChanged;
                Reload();
            };
            Unloaded += (_, _) =>
            {
                CurrentClientService.CurrentClientChanged -= OnCurrentClientChanged;
                SessionStore.SessionsChanged -= OnSessionsChanged;
            };
        }

        private void OnCurrentClientChanged(Client? client) => Dispatcher.InvokeAsync(Reload);

        private void OnSessionsChanged() => Dispatcher.InvokeAsync(Reload);

        private void Reload()
        {
            _sessions = SessionStore.LoadFor(MainWindow.SelectedClient);
            TotalSessionsText.Text = _sessions.Count.ToString();
            ShowSelectedDays();
            HighlightDaysWithSessions();
        }

        private static DateTime DayOf(SessionStore.SessionMeta session) => session.CreatedAtUtc.ToLocalTime().Date;

        private void ShowSelectedDays()
        {
            var days = SessionsCalendar.SelectedDates.Select(day => day.Date).Order().ToList();
            var sessions = _sessions.Where(session => days.Contains(DayOf(session))).Select(session => new SessionViewModel(session)).ToList();
            DaySessionsList.ItemsSource = sessions;
            NoSessionsText.Visibility = sessions.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            SelectedDateSessionsText.Text = sessions.Count.ToString();
            SelectedDateText.Text = Describe(days);
        }

        internal static string Describe(IReadOnlyList<DateTime> days) => days switch
        {
            [] => "Выберите дату",
            [var day] => $"Сессии за {day:dd MMMM yyyy}",
            [var first, .., var last] when (last - first).Days == days.Count - 1 => $"Сессии с {first:dd.MM.yy} по {last:dd.MM.yy}",
            _ => $"Выбрано дней: {days.Count}"
        };

        private void SessionsCalendar_SelectedDatesChanged(object sender, SelectionChangedEventArgs e)
        {
            ShowSelectedDays();
            HighlightDaysWithSessions();
        }

        // The buttons of a month exist only after the calendar has drawn it.
        private void Calendar_DisplayDateChanged(object? sender, CalendarDateChangedEventArgs e) =>
            Dispatcher.InvokeAsync(HighlightDaysWithSessions, DispatcherPriority.ContextIdle);

        private void SessionsCalendar_Loaded(object sender, RoutedEventArgs e) =>
            Dispatcher.InvokeAsync(HighlightDaysWithSessions, DispatcherPriority.ContextIdle);

        private void HighlightDaysWithSessions()
        {
            var days = _sessions.Select(DayOf).ToHashSet();
            foreach (var button in Descendants<CalendarDayButton>(SessionsCalendar))
                if (button.DataContext is DateTime day)
                    CalendarExtensions.SetHasSession(button, days.Contains(day.Date));
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match)
                    yield return match;
                foreach (var descendant in Descendants<T>(child))
                    yield return descendant;
            }
        }

        private void OpenSession(object? session)
        {
            if (session is SessionViewModel { Id: var id })
                ((MainWindow)Window.GetWindow(this)).OpenSession(id);
        }

        private void DaySessionsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSession(DaySessionsList.SelectedItem);

        private void OpenSessionButton_Click(object sender, RoutedEventArgs e) => OpenSession(((FrameworkElement)sender).DataContext);

        private void DaySessionsList_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            // In the title box these keys edit the title.
            if (e.Key is not (Key.Enter or Key.Right) || e.OriginalSource is System.Windows.Controls.TextBox)
                return;
            OpenSession(DaySessionsList.SelectedItem);
            e.Handled = true;
        }

        private void CalendarTitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var box = (System.Windows.Controls.TextBox)sender;
            if (box.DataContext is SessionViewModel session)
                SessionStore.Rename(session.Id, box.Text);
        }

        private void CalendarTitleTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            // Leaving the box saves the title.
            if (e.Key == Key.Enter)
                ((UIElement)sender).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        }
    }
}
