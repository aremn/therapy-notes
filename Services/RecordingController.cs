using System.IO;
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
        Task StartAsync();
        Task<(string? micPath, string? systemPath, int durationSeconds)> StopAsync();
    }

    public sealed record RecordedAudio(string MicPath, string SystemPath, int DurationSeconds, Client? Client);

    /// <summary>
    /// Records one session at a time. Earlier sessions are processed in the background, and their
    /// progress never hides that a recording is running. Call it from one thread.
    /// </summary>
    public sealed class RecordingController(Func<IRecorder> createRecorder, Func<RecordedAudio, Task<string>> process)
    {
        private IRecorder? _recorder;
        private Client? _client;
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
                await recorder.StartAsync();
                (_recorder, _client) = (recorder, client);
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
            if (_switching || _recorder is not { } recorder || _client is not { } client)
                return null;
            _switching = true;
            RecordedAudio audio;
            try
            {
                var (mic, system, seconds) = await recorder.StopAsync();
                audio = new RecordedAudio(
                    mic ?? throw new InvalidOperationException("Не удалось сохранить запись микрофона."),
                    system ?? throw new InvalidOperationException("Не удалось сохранить системный звук."),
                    seconds, client);
            }
            finally
            {
                _recorder = null;
                _switching = false;
                recorder.Dispose();
                Show(RecordingStatus.Ready);
            }

            Show(RecordingStatus.Preparing);
            try
            {
                var sessionId = await process(audio);
                // The transcript is saved. After a failure the recording stays, so the session is not lost.
                Delete(audio.MicPath);
                Delete(audio.SystemPath);
                Show(RecordingStatus.WaitingForAnalysis);
                return sessionId;
            }
            catch
            {
                Show(RecordingStatus.Ready);
                throw;
            }
        }

        private static void Delete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Error($"The recording {path} was not deleted: {ex.Message}");
            }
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
