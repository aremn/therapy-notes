using AudioRecorderTrayApp.Models;

namespace AudioRecorderTrayApp.Services
{
    public enum RecordingStatus
    {
        Ready,
        Recording,
        Preparing,
        WaitingForAnalysis,
        AnalysisReceived
    }

    public interface IRecorder : IDisposable
    {
        /// <summary>Raised once, on any thread, when a device or the disk fails during a recording.</summary>
        event Action<Exception>? Interrupted;
        /// <summary>Returns the files of the two tracks. They can be read even if the program ends without StopAsync.</summary>
        Task<(string Mic, string System)> StartAsync();

        /// <summary>Returns the duration in seconds.</summary>
        Task<int> StopAsync();
    }

    /// <param name="DurationSeconds">0 if not known. Then the end of the last phrase is used.</param>
    public sealed record RecordedAudio(string MicPath, string SystemPath, int DurationSeconds, Client? Client, DateTime StartedAtUtc)
    {
        /// <summary>Known before processing, so a session that is processed again is saved over itself.</summary>
        public Guid SessionId { get; init; } = Guid.NewGuid();

        /// <summary>Who was signed in when it was recorded. After a crash somebody else may be.</summary>
        public string? AccountId { get; init; } = App.Supabase?.Auth.CurrentSession?.User?.Id;
    }

    /// <summary>
    /// Records one session at a time. Earlier sessions are processed in the background, and their
    /// progress never hides that a recording is running. Call it from one thread.
    /// </summary>
    public sealed class RecordingController(Func<IRecorder> createRecorder, Func<RecordedAudio, Task<string>> process) : IDisposable
    {
        private IRecorder? _recorder;
        private UnfinishedRecording? _recording;
        private bool _switching;

        public event Action? Changed;

        /// <summary>The recording can no longer continue. Stop it to keep what was recorded.</summary>
        public event Action<Exception>? Interrupted;
        public RecordingStatus Status { get; private set; }
        public bool IsRecording => _recorder != null;

        /// <summary>The session belongs to this client, whatever is selected when processing ends.</summary>
        public async Task StartAsync(Client client)
        {
            if (_switching || IsRecording)
                return;
            _switching = true;
            var recorder = createRecorder();
            recorder.Interrupted += error => Interrupted?.Invoke(error);
            try
            {
                var (mic, system) = await recorder.StartAsync();
                _recording = UnfinishedRecording.Begin(new RecordedAudio(mic, system, 0, client, DateTime.UtcNow));
                _recorder = recorder;
            }
            catch
            {
                recorder.Dispose();
                throw;
            }
            finally
            {
                _switching = false;
            }

            Show(RecordingStatus.Recording);
        }

        /// <summary>Returns the id of the saved session, or null if nothing was being recorded.</summary>
        public async Task<string?> StopAsync()
        {
            if (_switching || _recorder is not { } recorder || _recording is not { } recording)
                return null;
            _switching = true;
            int seconds;
            try
            {
                seconds = await recorder.StopAsync();
            }
            finally
            {
                (_recorder, _recording) = (null, null);
                _switching = false;
                recorder.Dispose();
                Show(RecordingStatus.Ready);
            }

            return await ProcessAsync(recording, recording.Audio with { DurationSeconds = seconds });
        }

        /// <summary>
        /// Processes what earlier runs recorded but did not finish. One that fails again stays for the next start.
        /// </summary>
        public async Task<(int Saved, int Failed)> ProcessUnfinishedAsync()
        {
            var (saved, failed) = (0, 0);
            WorkFiles.DeleteLeftovers();
            foreach (var recording in UnfinishedRecording.TakeAll())
            {
                try
                {
                    // The program ended after the session was saved and before the recording was deleted.
                    if (SessionStore.Contains(recording.Audio.SessionId.ToString("D")))
                    {
                        recording.Finish();
                        continue;
                    }

                    await ProcessAsync(recording, recording.Audio);
                    saved++;
                }
                catch (Exception ex)
                {
                    Logger.Error($"The recording {recording.Audio.MicPath} was not processed: {ex}");
                    failed++;
                }
            }

            return (saved, failed);
        }

        private async Task<string> ProcessAsync(UnfinishedRecording recording, RecordedAudio audio)
        {
            using (recording)
            {
                Show(RecordingStatus.Preparing);
                try
                {
                    var sessionId = await process(audio);
                    recording.Finish();
                    Show(RecordingStatus.WaitingForAnalysis);
                    return sessionId;
                }
                catch (Exception ex)
                {
                    if (ex is NoSpeechException)
                        recording.KeepAudioOnly();
                    Show(RecordingStatus.Ready);
                    throw;
                }
            }
        }

        /// <summary>Closes the audio files. The next start of the program processes them.</summary>
        public void Dispose()
        {
            _recorder?.Dispose();
            _recording?.Dispose();
        }

        public void Show(RecordingStatus status)
        {
            if (IsRecording)
                status = RecordingStatus.Recording;
            if (status == Status)
                return;
            Status = status;
            Changed?.Invoke();
        }
    }
}
