using System;
using System.Threading.Tasks;
using System.Windows;
using Velopack;
using Velopack.Sources;
using AudioRecorderTrayApp;

namespace AudioRecorderTrayApp
{
    public partial class UpdateWindow : Window
    {
        private readonly MainWindow _mainWindow;
        public UpdateWindow(MainWindow mainWindow)
        {
            InitializeComponent();
            _mainWindow = mainWindow;
            Loaded += async (s, e) => await CheckForUpdatesAsync();
        }

        private async Task CheckForUpdatesAsync()
        {
            try
            {
                var updateUrl = Environment.GetEnvironmentVariable("UPDATE_FEED_URL");
                if (string.IsNullOrWhiteSpace(updateUrl))
                {
                    LaunchMainWindow();
                    return;
                }

                Services.Logger.Info($"Checking for updates at {updateUrl}");
                var mgr = new UpdateManager(new SimpleWebSource(updateUrl));
                StatusText.Text = "Проверка наличия обновлений...";
                var updateInfo = await mgr.CheckForUpdatesAsync();
                if (updateInfo != null)
                {
                    Services.Logger.Info($"Installing the update {updateInfo.TargetFullRelease.Version}");
                    StatusText.Text = $"Загрузка обновления v{updateInfo.TargetFullRelease.Version}...";
                    await mgr.DownloadUpdatesAsync(updateInfo);
                    StatusText.Text = "Установка и перезапуск...";
                    await Task.Delay(1500);
                    mgr.ApplyUpdatesAndRestart(updateInfo);
                }
                else
                {
                    StatusText.Text = "Обновления не найдены. Запуск...";
                    await Task.Delay(500);
                    LaunchMainWindow();
                }
            }
            catch (Exception ex)
            {
                Services.Logger.Error($"The update failed: {ex}");
                StatusText.Text = "Не удалось обновиться. Запуск...";
                await Task.Delay(1500);
                LaunchMainWindow();
            }
        }

        private void LaunchMainWindow()
        {
            System.Windows.Application.Current.MainWindow = _mainWindow;
            _mainWindow.Show();
            this.Close();
        }
    }
}
