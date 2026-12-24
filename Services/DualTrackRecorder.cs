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
        private readonly object _files = new();
        private readonly Stopwatch _sw = new();
        private int _interrupted;
        private readonly TaskCompletionSource _micStopped = new(), _loopbackStopped = new();
        public event Action<Exception>? Interrupted;

        public Task<(string Mic, string System)> StartAsync()
        {
            Logger.Info("DualTrackRecorder.StartAsync");
            var appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioRecorderTrayApp", "temp");
            Directory.CreateDirectory(appDir);
            var micPath = Path.Combine(appDir, $"mic_{Guid.NewGuid():N}.wav");
            var systemPath = Path.Combine(appDir, $"sys_{Guid.NewGuid():N}.wav");
            Logger.Info($"Paths: mic={micPath}, sys={systemPath}");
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
            _micWriter = OpenTrack(micPath, _mic.WaveFormat);
            _loopWriter = OpenTrack(systemPath, _loopback.WaveFormat);
            Logger.Info($"Formats: mic={_mic.WaveFormat}, loop={_loopback.WaveFormat}");
            _mic.DataAvailable += (_, a) => Write(() => _micWriter, a);
            _loopback.DataAvailable += (_, a) => Write(() => _loopWriter, a);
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
            return Task.FromResult((micPath, systemPath));
        }

        private void Write(Func<WaveFileWriter?> track, WaveInEventArgs audio)
        {
            try
            {
                // A device can still send audio while the files are being closed.
                lock (_files)
                {
                    if (track() is { } writer)
                    {
                        FillGap(writer, _sw.Elapsed, audio.BytesRecorded);
                        Append(writer, audio.Buffer, audio.BytesRecorded);
                    }
                }
            }
            catch (Exception ex)
            {
                Interrupt(ex);
            }
        }

        /// <summary>Saves the header at once. While the computer plays nothing, the system track gets no data, and
        /// after a crash an empty file would stop the recovery of the microphone track too.</summary>
        internal static WaveFileWriter OpenTrack(string path, WaveFormat format)
        {
            var track = new WaveFileWriter(path, format);
            track.Flush();
            return track;
        }

        /// <summary>Completes the file every few seconds, so a crash loses only the last of them.</summary>
        internal static void Append(WaveFileWriter track, byte[] buffer, int count)
        {
            var portion = track.WaveFormat.AverageBytesPerSecond * 5;
            var before = track.Length / portion;
            track.Write(buffer, 0, count);
            if (track.Length / portion != before)
                track.Flush();
        }

        /// <summary>
        /// While the computer plays nothing, the system track gets no data. Without silence in its place, the
        /// client's words would move to an earlier time and stand before the questions they answer.
        /// </summary>
        internal static void FillGap(WaveFileWriter track, TimeSpan recorded, int incoming)
        {
            var format = track.WaveFormat;
            var missing = (long)(recorded.TotalSeconds * format.AverageBytesPerSecond) - track.Length - incoming;
            if (missing < format.AverageBytesPerSecond / 2) // buffers always arrive a little late
                return;
            var second = new byte[format.AverageBytesPerSecond];
            for (missing -= missing % format.BlockAlign; missing > 0; missing -= second.Length)
                Append(track, second, (int)Math.Min(missing, second.Length));
        }

        private void Interrupt(Exception? error)
        {
            if (error == null || Interlocked.Exchange(ref _interrupted, 1) == 1)
                return;
            Logger.Error($"Recording was interrupted: {error}");
            Interrupted?.Invoke(error);
        }

        public async Task<int> StopAsync()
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
            Logger.Info($"DualTrackRecorder.Stopped duration={duration}s");
            return duration;
        }

        private void DisposeWriters()
        {
            lock (_files)
            {
                Close(_micWriter);
                Close(_loopWriter);
                _micWriter = null;
                _loopWriter = null;
            }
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
            // First the captures: they write to the files until they are stopped.
            DisposeCaptures();
            DisposeWriters();
        }
    }
}
