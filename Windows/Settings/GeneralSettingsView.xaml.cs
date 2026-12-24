using System.Windows.Controls;
using System.Windows;
using NAudio.CoreAudioApi;
using Microsoft.Win32;

namespace AudioRecorderTrayApp
{
    public partial class GeneralSettingsView : System.Windows.Controls.UserControl
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "AudioRecorderTrayApp";

        private readonly Dictionary<string, string> _microphoneDevices = new Dictionary<string, string>();
        public GeneralSettingsView()
        {
            InitializeComponent();
            LoadMicrophones();
            LoadAndSetCurrentTheme();
            LoadAndSetVolumes();
            StartupToggleButton.IsChecked = IsStartupEnabled();
            AutoRecordToggle.IsChecked = AppSettings.Current.AutoRecordOnCall;
        }

        private void LoadAndSetCurrentTheme()
        {
            var savedThemeName = AppSettings.Current.Theme;
            var itemToSelect = ThemeComboBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x => x.Content.ToString() == savedThemeName);
            if (itemToSelect != null)
            {
                ThemeComboBox.SelectedItem = itemToSelect;
            }
            else
            {
                ThemeComboBox.SelectedIndex = 2;
            }
        }

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ThemeComboBox.SelectedItem is ComboBoxItem selectedItem)
            {
                var themeName = selectedItem.Content.ToString();
                Theme theme = themeName switch
                {
                    "Темная" => Theme.Dark,
                    "Системная" => Theme.System,
                    _ => Theme.Light,
                };
                ThemeManager.ApplyTheme(theme);
                AppSettings.Current.Theme = themeName!;
                AppSettings.Save();
            }
        }

        private void LoadAndSetVolumes()
        {
            MicVolumeSlider.Value = AppSettings.Current.MicrophoneVolume * 100;
            SystemVolumeSlider.Value = AppSettings.Current.SystemVolume * 100;
            MicVolumeLabel.Text = $"{MicVolumeSlider.Value:F0}%";
            SystemVolumeLabel.Text = $"{SystemVolumeSlider.Value:F0}%";
        }

        private void MicVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (MicVolumeLabel != null)
            {
                MicVolumeLabel.Text = $"{e.NewValue:F0}%";
                AppSettings.Current.MicrophoneVolume = e.NewValue / 100.0;
                AppSettings.Save();
            }
        }

        private void SystemVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (SystemVolumeLabel != null)
            {
                SystemVolumeLabel.Text = $"{e.NewValue:F0}%";
                AppSettings.Current.SystemVolume = e.NewValue / 100.0;
                AppSettings.Save();
            }
        }

        private void LoadMicrophones()
        {
            MicrophoneComboBox.Items.Clear();
            _microphoneDevices.Clear();
            var enumerator = new MMDeviceEnumerator();
            var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            foreach (var device in devices)
            {
                if (!_microphoneDevices.ContainsKey(device.FriendlyName))
                {
                    _microphoneDevices.Add(device.FriendlyName, device.ID);
                    MicrophoneComboBox.Items.Add(device.FriendlyName);
                }
            }

            var savedId = AppSettings.Current.SelectedMicrophoneId;
            if (!string.IsNullOrEmpty(savedId) && _microphoneDevices.ContainsValue(savedId))
            {
                var kv = _microphoneDevices.FirstOrDefault(x => x.Value == savedId);
                if (kv.Key != null)
                {
                    MicrophoneComboBox.SelectedItem = kv.Key;
                }
            }
            else if (MicrophoneComboBox.Items.Count > 0)
            {
                MicrophoneComboBox.SelectedIndex = 0;
            }
        }

        private void MicrophoneComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (MicrophoneComboBox.SelectedItem is string selectedName)
            {
                if (_microphoneDevices.TryGetValue(selectedName, out var deviceId))
                {
                    AppSettings.Current.SelectedMicrophoneId = deviceId;
                    AppSettings.Save();
                }
            }
        }

        private void StartupToggleButton_CheckedChanged(object sender, RoutedEventArgs e)
        {
            try
            {
                SetStartup(StartupToggleButton.IsChecked == true);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
            {
                Services.Logger.Error($"Start with Windows was not changed: {ex.Message}");
                new NotificationWindow("Не удалось изменить автозапуск: Windows запретила доступ к реестру.").Show();
            }
        }

        private void AutoRecordToggle_Changed(object sender, RoutedEventArgs e)
        {
            AppSettings.Current.AutoRecordOnCall = AutoRecordToggle.IsChecked == true;
            AppSettings.Save();
            System.Windows.Application.Current.Windows.OfType<MainWindow>().FirstOrDefault()?.ApplyAutoRecordSetting();
        }

        private static bool IsStartupEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is string { Length: > 0 };
        }

        private static void SetStartup(bool enable)
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enable)
                key.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue(RunName, throwOnMissingValue: false);
        }
    }
}
