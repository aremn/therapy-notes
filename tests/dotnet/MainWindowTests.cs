using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using AudioRecorderTrayApp;
using Xunit;

public class MainWindowTests
{
    [Fact]
    public void Main_window_can_be_created()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                new App().InitializeComponent();
                var window = new MainWindow();
                Assert.Equal("Готов к записи", ((TextBlock)window.FindName("RecordingStatusText")).Text);
                if (Environment.GetEnvironmentVariable("SCREENSHOT") is { } path)
                    Save((FrameworkElement)window.Content, path);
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
        content.Measure(new Size(1280, 720));
        content.Arrange(new Rect(0, 0, 1280, 720));
        content.UpdateLayout();
        var bitmap = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
