using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AudioRecorderTrayApp;
using AudioRecorderTrayApp.Services;
using Xunit;

[Collection("Private files")]
public sealed class MainWindowTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("therapy-notes-").FullName;
    private readonly (string Root, string Sessions) _original = (PrivateFile.Root, SessionStore.FilePath);

    public MainWindowTests() => (PrivateFile.Root, SessionStore.FilePath) = (_folder, Path.Combine(_folder, "sessions.json"));

    public void Dispose()
    {
        (PrivateFile.Root, SessionStore.FilePath) = _original;
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Main_window_shows_a_report() => OnInterfaceThread(() =>
    {
        CreateApplication().InitializeComponent();
        var window = new MainWindow();
        Assert.Equal("Готов к записи", ((TextBlock)window.FindName("RecordingStatusText")).Text);

        var demo = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "demo-dialogue.txt"));
        var report = JsonSerializer.Deserialize<AnalysisReport>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "demo-report.json")))!;
        var view = new SessionReportView("demo", demo);
        view.BindReport(report);
        window.ShowInMainArea(view);
        EnterSendsAQuestion((SessionChatView)view.FindName("Chat"));
        Assert.Equal(Visibility.Visible, ((FrameworkElement)view.FindName("DetailsPanel")).Visibility);
        AdminWindowAsksForAFile(new AdminWindow());
        AnUnsentSessionCanBeSentAgain();
        if (Environment.GetEnvironmentVariable("SCREENSHOT") is { } path)
        {
            var content = (FrameworkElement)window.Content;
            window.Content = null;
            Save(content, path);
        }
    });

    [Theory]
    [InlineData(65, "01:05")]
    [InlineData(3725, "1:02:05")]
    public void Time_continues_after_an_hour(double seconds, string expected) =>
        Assert.Equal(expected, TranscriptLines.FormatTime(seconds));

    private static void AdminWindowAsksForAFile(AdminWindow window)
    {
        ((Button)window.FindName("TranscribeButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("Выберите существующий файл", ((TextBlock)window.FindName("StatusText")).Text);
    }

    private static void AnUnsentSessionCanBeSentAgain()
    {
        SessionStore.AddOrUpdate(new() { Id = "unsent", AwaitsUpload = true });
        var view = new SessionReportView("unsent", "client: a");
        var (status, button) = ((TextBlock)view.FindName("AnalysisStatusText"), (Button)view.FindName("SendAgainButton"));
        Assert.Equal(("Сессия не отправлена на анализ.", Visibility.Visible), (status.Text, button.Visibility));

        Assert.True(TextUploader.TryBegin("unsent"));
        Assert.False(TextUploader.TryBegin("unsent"));
        TextUploader.ReportFailure("unsent");
        Assert.False(TextUploader.IsSending("unsent"));

        SessionStore.MarkUploaded("unsent");
        view = new SessionReportView("unsent", "client: a");
        Assert.Equal(Visibility.Collapsed, ((Button)view.FindName("SendAgainButton")).Visibility);
    }

    private static void EnterSendsAQuestion(SessionChatView chat)
    {
        // There is no server here, so the answer is an error message.
        var box = (TextBox)chat.FindName("QuestionBox");
        box.Text = "Что было главным?";
        using var source = new HwndSource(new HwndSourceParameters());
        foreach (var kind in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
        {
            var press = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = kind };
            box.RaiseEvent(press);
            if (press.Handled)
                break;
        }
        Assert.Equal([true, false], chat.Messages.Select(message => message.IsMine));
        Assert.Equal("Что было главным?", chat.Messages[0].Text);
        Assert.StartsWith("Не удалось", chat.Messages[1].Text);
        Assert.Empty(box.Text);
    }

    // The constructor queues the real start, which needs a server and a login.
    private static App CreateApplication()
    {
        var hooks = Dispatcher.CurrentDispatcher.Hooks;
        DispatcherHookEventHandler cancel = (_, e) => e.Operation.Abort();
        hooks.OperationPosted += cancel;
        var app = new App();
        hooks.OperationPosted -= cancel;
        return app;
    }

    private static void OnInterfaceThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }

    private static void Save(FrameworkElement content, string path)
    {
        var size = new Size(1440, 900);
        // The chart draws only inside a window.
        var window = new Window
        {
            Content = content, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Width = size.Width, Height = size.Height,
            Left = -10000, ShowActivated = false, ShowInTaskbar = false
        };
        window.Show();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        var bitmap = new RenderTargetBitmap(1440, 900, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
