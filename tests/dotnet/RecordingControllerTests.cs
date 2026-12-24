using System.IO;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;
using Xunit;

public class RecordingControllerTests
{
    private sealed class FakeRecorder(Exception? startError = null, string mic = "mic.wav", string system = "system.wav") : IRecorder
    {
        public event Action<Exception>? Interrupted;
        public void Break(Exception error) => Interrupted?.Invoke(error);
        public bool Disposed { get; private set; }
        public Task StartAsync() => startError == null ? Task.CompletedTask : Task.FromException(startError);
        public Task<(string? micPath, string? systemPath, int durationSeconds)> StopAsync() =>
            Task.FromResult<(string?, string?, int)>((mic, system, 60));
        public void Dispose() => Disposed = true;
    }

    private static readonly Client Anna = new() { Id = "anna", Name = "Anna" };
    private static readonly Client Oleg = new() { Id = "oleg", Name = "Oleg" };

    [Fact]
    public async Task Session_goes_to_the_client_who_was_recorded()
    {
        RecordedAudio? processed = null;
        var recording = new RecordingController(() => new FakeRecorder(), audio =>
        {
            processed = audio;
            return Task.FromResult("session");
        });

        await recording.StartAsync(Anna);
        await recording.StartAsync(Oleg);

        Assert.Equal("session", await recording.StopAsync());
        Assert.Equal(new RecordedAudio("mic.wav", "system.wav", 60, Anna), processed);
        Assert.Equal(RecordingStatus.WaitingForAnalysis, recording.Status);
    }

    [Fact]
    public async Task Progress_of_an_earlier_session_does_not_hide_the_current_recording()
    {
        var transcription = new TaskCompletionSource<string>();
        var recording = new RecordingController(() => new FakeRecorder(), _ => transcription.Task);
        await recording.StartAsync(Anna);
        var first = recording.StopAsync();
        Assert.Equal(RecordingStatus.Preparing, recording.Status);

        await recording.StartAsync(Oleg);
        transcription.SetResult("first");
        await first;
        recording.Show(RecordingStatus.AnalysisReceived);
        recording.Show(RecordingStatus.Ready);

        Assert.True(recording.IsRecording);
        Assert.Equal(RecordingStatus.Recording, recording.Status);
    }

    [Fact]
    public async Task Lost_microphone_is_reported_and_the_recorded_part_is_kept()
    {
        var recorder = new FakeRecorder();
        var recording = new RecordingController(() => recorder, _ => Task.FromResult("session"));
        Exception? reported = null;
        recording.Interrupted += error => reported = error;
        await recording.StartAsync(Anna);

        recorder.Break(new IOException("device removed"));

        Assert.Equal("device removed", reported?.Message);
        Assert.Equal("session", await recording.StopAsync());
    }

    [Fact]
    public async Task Failed_start_leaves_nothing_running()
    {
        var broken = new FakeRecorder(new InvalidOperationException("no microphone"));
        var recording = new RecordingController(() => broken, _ => Task.FromResult("session"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => recording.StartAsync(Anna));

        Assert.True(broken.Disposed);
        Assert.False(recording.IsRecording);
        Assert.Equal(RecordingStatus.Ready, recording.Status);
        Assert.Null(await recording.StopAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Recording_is_deleted_only_after_its_transcript_is_saved(bool saved)
    {
        string mic = Path.GetTempFileName(), system = Path.GetTempFileName();
        var recording = new RecordingController(
            () => new FakeRecorder(mic: mic, system: system),
            _ => saved ? Task.FromResult("session") : Task.FromException<string>(new IOException("disk full")));
        await recording.StartAsync(Anna);

        await Record.ExceptionAsync(recording.StopAsync);

        Assert.Equal((!saved, !saved), (File.Exists(mic), File.Exists(system)));
        File.Delete(mic);
        File.Delete(system);
    }

    [Fact]
    public async Task Failed_processing_returns_to_ready()
    {
        var recording = new RecordingController(
            () => new FakeRecorder(), _ => Task.FromException<string>(new InvalidOperationException("no model")));
        await recording.StartAsync(Anna);

        await Assert.ThrowsAsync<InvalidOperationException>(recording.StopAsync);

        Assert.Equal(RecordingStatus.Ready, recording.Status);
    }
}
