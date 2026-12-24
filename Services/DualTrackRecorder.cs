using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRecorderTrayApp.Services
{
    public sealed class DualTrackRecorder : IRecorder
    {
        private WasapiCapture? _mic;
        private WasapiLoopbackCapture? _loopback;
        private WaveFileWriter? _micWriter;
        private WaveFileWriter? _loopWriter;
        private readonly Stopwatch _sw = new();
        private int _interrupted;
        private readonly TaskCompletionSource _micStopped = new(), _loopbackStopped = new();
        public event Action<Exception>? Interrupted;
        public string? MicPath { get; private set; }
        public string? SystemPath { get; private set; }

        public async Task StartAsync()
        {
            Logger.Info("DualTrackRecorder.StartAsync");
            var appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioRecorderTrayApp", "temp");
            Directory.CreateDirectory(appDir);
            MicPath = Path.Combine(appDir, $"mic_{Guid.NewGuid():N}.wav");
            SystemPath = Path.Combine(appDir, $"sys_{Guid.NewGuid():N}.wav");
            Logger.Info($"Paths: mic={MicPath}, sys={SystemPath}");
            MMDevice? micDevice = null;
            try
            {
                var enumerator = new MMDeviceEnumerator();
                if (!string.IsNullOrWhiteSpace(AppSettings.Current.SelectedMicrophoneId))
                {
                    micDevice = enumerator.GetDevice(AppSettings.Current.SelectedMicrophoneId);
                }
                else
                {
                    micDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn($"The selected microphone is not available, using the default one: {ex.Message}");
            }

            _mic = micDevice != null ? new WasapiCapture(micDevice) : new WasapiCapture();
            _loopback = new WasapiLoopbackCapture();
            _micWriter = new WaveFileWriter(MicPath!, _mic.WaveFormat);
            _loopWriter = new WaveFileWriter(SystemPath!, _loopback.WaveFormat);
            Logger.Info($"Formats: mic={_mic.WaveFormat}, loop={_loopback.WaveFormat}");
            _mic.DataAvailable += (_, a) => Write(_micWriter, a);
            _loopback.DataAvailable += (_, a) => Write(_loopWriter, a);
            _mic.RecordingStopped += (_, a) =>
            {
                _micStopped.TrySetResult();
                Interrupt(a.Exception);
            };
            _loopback.RecordingStopped += (_, a) =>
            {
                _loopbackStopped.TrySetResult();
                Interrupt(a.Exception);
            };
            _mic.StartRecording();
            _loopback.StartRecording();
            _sw.Restart();
            Logger.Info("DualTrackRecorder.Started");
            await Task.CompletedTask;
        }

        private void Write(WaveFileWriter? writer, WaveInEventArgs audio)
        {
            try
            {
                writer?.Write(audio.Buffer, 0, audio.BytesRecorded);
            }
            catch (Exception ex)
            {
                Interrupt(ex);
            }
        }

        private void Interrupt(Exception? error)
        {
            if (error == null || Interlocked.Exchange(ref _interrupted, 1) == 1)
                return;
            Logger.Error($"Recording was interrupted: {error}");
            Interrupted?.Invoke(error);
        }

        public async Task<(string? micPath, string? systemPath, int durationSeconds)> StopAsync()
        {
            Logger.Info("DualTrackRecorder.StopAsync");
            try
            {
                _mic?.StopRecording();
            }
            catch (Exception ex)
            {
                Logger.Warn($"mic stop: {ex.Message}");
            }

            try
            {
                _loopback?.StopRecording();
            }
            catch (Exception ex)
            {
                Logger.Warn($"loop stop: {ex.Message}");
            }

            _sw.Stop();
            // The last buffers arrive before these events. A device that failed may never send one.
            await Task.WhenAny(Task.WhenAll(_micStopped.Task, _loopbackStopped.Task), Task.Delay(TimeSpan.FromSeconds(2)));
            DisposeWriters();
            DisposeCaptures();
            var duration = (int)Math.Round(_sw.Elapsed.TotalSeconds);
            Logger.Info($"DualTrackRecorder.Stopped duration={duration}s mic={MicPath} sys={SystemPath}");
            return (MicPath, SystemPath, duration);
        }

        private void DisposeWriters()
        {
            Close(_micWriter);
            Close(_loopWriter);
            _micWriter = null;
            _loopWriter = null;
        }

        private void DisposeCaptures()
        {
            Close(_mic);
            Close(_loopback);
            _mic = null;
            _loopback = null;
        }

        // A device that failed must not prevent the other track from being closed and saved.
        private static void Close(IDisposable? resource)
        {
            try
            {
                resource?.Dispose();
            }
            catch (Exception ex)
            {
                Logger.Error($"{resource!.GetType().Name} was not closed: {ex}");
            }
        }

        public void Dispose()
        {
            DisposeWriters();
            DisposeCaptures();
        }
    }
}
