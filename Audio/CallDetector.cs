using System.Diagnostics;
using System.Runtime.InteropServices;
using AudioRecorderTrayApp.Services;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace AudioRecorderTrayApp
{
    /// <summary>Notices calls by the programs that use the microphone.</summary>
    public sealed class CallDetector : IDisposable
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
        private const float Silence = 0.0001f;

        private static readonly HashSet<string> CallPrograms =
            new(StringComparer.OrdinalIgnoreCase) { "discord", "zoom", "skype", "telegram", "teams", "ms-teams" };

        // Browsers use the microphone for other things too, so the window title must name a call service.
        private static readonly HashSet<string> Browsers =
            new(StringComparer.OrdinalIgnoreCase) { "chrome", "firefox", "msedge", "opera" };
        private static readonly string[] CallTitles = ["meet", "zoom", "teams"];

        private readonly CancellationTokenSource _stopped = new();
        private readonly CallTracker _tracker = new();

        /// <summary>Raised once per call, on a background thread.</summary>
        public event Action? CallStarted;

        public void Start() => _ = Task.Run(WatchAsync);

        private async Task WatchAsync()
        {
            using var timer = new PeriodicTimer(Interval);
            using var devices = new MMDeviceEnumerator();
            try
            {
                while (await timer.WaitForNextTickAsync(_stopped.Token))
                {
                    try
                    {
                        var (capturing, heard) = ProgramsWithMicrophone(devices);
                        if (_tracker.Update(heard.FirstOrDefault(IsCall), capturing))
                            CallStarted?.Invoke();
                    }
                    catch (Exception ex) when (ex is COMException or InvalidOperationException)
                    {
                        Logger.Warn($"The microphones were not checked, a device or a program has just gone: {ex.Message}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Disposed.
            }
        }

        private static bool IsCall(string program) =>
            CallPrograms.Contains(program) || (Browsers.Contains(program) && HasCallTitle(program));

        private static bool HasCallTitle(string browser)
        {
            var processes = Process.GetProcessesByName(browser);
            try
            {
                return processes.Any(process => CallTitles.Any(title => process.MainWindowTitle.Contains(title, StringComparison.OrdinalIgnoreCase)));
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }

        /// <summary>The programs that hold a microphone, and those of them where it is not silent.</summary>
        private static (HashSet<string> Capturing, HashSet<string> Heard) ProgramsWithMicrophone(MMDeviceEnumerator devices)
        {
            var capturing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var heard = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (device)
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (var i = 0; i < sessions.Count; i++)
                    {
                        using var session = sessions[i];
                        if (session.State != AudioSessionState.AudioSessionStateActive || NameOf(session.GetProcessID) is not { } program)
                            continue;
                        capturing.Add(program);
                        if (session.AudioMeterInformation.MasterPeakValue > Silence)
                            heard.Add(program);
                    }
                }
            }

            return (capturing, heard);
        }

        private static string? NameOf(uint processId)
        {
            try
            {
                using var process = Process.GetProcessById((int)processId);
                return process.ProcessName;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // The program was closed meanwhile.
                return null;
            }
        }

        public void Dispose() => _stopped.Cancel();
    }
}
