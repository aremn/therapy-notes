using System.IO;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;
using NAudio.Wave;
using Xunit;

[Collection("Private files")]
public sealed class RecordingControllerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("therapy-notes-").FullName;
    private readonly string _originalRoot = PrivateFile.Root;

    public RecordingControllerTests() => PrivateFile.Root = _folder;

    public void Dispose()
    {
        PrivateFile.Root = _originalRoot;
        Directory.Delete(_folder, recursive: true);
    }

    private string NewTrack()
    {
        var path = Path.Combine(_folder, $"{Guid.NewGuid():N}.wav");
        File.WriteAllText(path, "audio");
        return path;
    }

    private sealed class FakeRecorder(Exception? startError = null, string mic = "mic.wav", string system = "system.wav") : IRecorder
    {
        public event Action<Exception>? Interrupted;
        public void Break(Exception error) => Interrupted?.Invoke(error);
        public bool Disposed { get; private set; }
        public Task<(string Mic, string System)> StartAsync() =>
            startError == null ? Task.FromResult((mic, system)) : Task.FromException<(string, string)>(startError);
        public Task<int> StopAsync() => Task.FromResult(60);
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
        Assert.Equal(new RecordedAudio("mic.wav", "system.wav", 60, Anna, processed!.StartedAtUtc) { SessionId = processed.SessionId }, processed);
        Assert.Equal(RecordingStatus.WaitingForAnalysis, recording.Status);
    }

    [Fact]
    public async Task Progress_of_an_earlier_session_does_not_hide_the_current_recording()
    {
        var transcription = new TaskCompletionSource<string>();
        using var recording = new RecordingController(() => new FakeRecorder(), _ => transcription.Task);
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
        string mic = NewTrack(), system = NewTrack();
        var recording = new RecordingController(
            () => new FakeRecorder(mic: mic, system: system),
            _ => saved ? Task.FromResult("session") : Task.FromException<string>(new IOException("disk full")));
        await recording.StartAsync(Anna);

        await Record.ExceptionAsync(recording.StopAsync);

        Assert.Equal((!saved, !saved), (File.Exists(mic), File.Exists(system)));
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

    [Fact]
    public async Task Recording_cut_off_by_an_exit_is_processed_once_at_the_next_start()
    {
        string mic = NewTrack(), system = NewTrack();
        var first = new RecordingController(() => new FakeRecorder(mic: mic, system: system), _ => Task.FromResult("never"));
        await first.StartAsync(Anna);

        var processed = new List<RecordedAudio>();
        RecordingController NextStart() => new(() => new FakeRecorder(), audio =>
        {
            processed.Add(audio);
            return Task.FromResult("session");
        });
        // Another copy of the program must not touch a recording that is still running.
        Assert.Equal((0, 0), await NextStart().ProcessUnfinishedAsync());
        first.Dispose();

        Assert.Equal((1, 0), await NextStart().ProcessUnfinishedAsync());
        Assert.Equal((0, 0), await NextStart().ProcessUnfinishedAsync());
        var audio = Assert.Single(processed);
        Assert.Equal(("anna", mic, system, 0), (audio.Client!.Id, audio.MicPath, audio.SystemPath, audio.DurationSeconds));
        Assert.False(File.Exists(mic) || File.Exists(system));
    }

    [Fact]
    public async Task Session_saved_just_before_a_crash_is_not_saved_twice()
    {
        var mic = NewTrack();
        var tries = new List<Guid>();
        RecordingController Program() => new(() => new FakeRecorder(mic: mic, system: NewTrack()), audio =>
        {
            tries.Add(audio.SessionId);
            return Task.FromException<string>(new IOException("the program ended"));
        });
        var recording = Program();
        await recording.StartAsync(Anna);
        await Assert.ThrowsAsync<IOException>(recording.StopAsync);
        Assert.Equal((0, 1), await Program().ProcessUnfinishedAsync());
        Assert.Single(tries.Distinct());

        SessionStore.AddOrUpdate(new SessionStore.SessionMeta { Id = tries[0].ToString("D") });

        Assert.Equal((0, 0), await Program().ProcessUnfinishedAsync());
        Assert.Equal(2, tries.Count);
        Assert.False(File.Exists(mic));
    }

    [Fact]
    public async Task Failed_processing_is_tried_again_at_the_next_start()
    {
        var mic = NewTrack();
        var works = false;
        RecordingController Program() => new(() => new FakeRecorder(mic: mic, system: NewTrack()),
            _ => works ? Task.FromResult("session") : Task.FromException<string>(new IOException("no model")));
        var recording = Program();
        await recording.StartAsync(Anna);
        await Assert.ThrowsAsync<IOException>(recording.StopAsync);

        Assert.Equal((0, 1), await Program().ProcessUnfinishedAsync());
        Assert.True(File.Exists(mic));
        works = true;
        Assert.Equal((1, 0), await Program().ProcessUnfinishedAsync());
        Assert.False(File.Exists(mic));
    }

    [Fact]
    public void Track_without_sound_can_be_read_when_the_program_ended_without_closing_it()
    {
        var path = Path.Combine(_folder, "track.wav");
        using var writer = DualTrackRecorder.OpenTrack(path, WaveFormat.CreateIeeeFloatWaveFormat(48_000, 2));

        var converted = Path.Combine(_folder, "converted.wav");
        TranscriptionService.ConvertForModel(CopyOfOpen(path), converted);
        using var reader = new WaveFileReader(converted);
        Assert.Equal(TimeSpan.Zero, reader.TotalTime);
    }

    [Fact]
    public void Track_can_be_read_when_the_program_ended_without_closing_it()
    {
        var path = Path.Combine(_folder, "track.wav");
        var second = new byte[16_000 * 2];
        using var writer = new WaveFileWriter(path, new WaveFormat(16_000, 16, 1));
        for (var i = 0; i < 12; i++)
            DualTrackRecorder.Append(writer, second, second.Length);

        using var reader = new WaveFileReader(CopyOfOpen(path));
        Assert.InRange(reader.TotalTime.TotalSeconds, 10, 12);
    }

    [Fact]
    public void Silence_of_the_computer_takes_its_time_in_the_track()
    {
        using var track = DualTrackRecorder.OpenTrack(Path.Combine(_folder, "track.wav"), new WaveFormat(16_000, 16, 1));
        var tenth = new byte[3_200];

        DualTrackRecorder.FillGap(track, TimeSpan.FromSeconds(30), tenth.Length);
        DualTrackRecorder.Append(track, tenth, tenth.Length);
        Assert.Equal(TimeSpan.FromSeconds(30), track.TotalTime);

        DualTrackRecorder.FillGap(track, TimeSpan.FromSeconds(30.4), tenth.Length);
        Assert.Equal(TimeSpan.FromSeconds(30), track.TotalTime);
    }

    [Fact]
    public async Task Audio_without_recognised_speech_is_kept_and_not_tried_again()
    {
        string mic = NewTrack(), system = NewTrack();
        RecordingController Program() => new(() => new FakeRecorder(mic: mic, system: system),
            audio => Task.FromException<string>(new NoSpeechException(audio)));
        var recording = Program();
        await recording.StartAsync(Anna);
        await Assert.ThrowsAsync<NoSpeechException>(recording.StopAsync);

        Assert.True(File.Exists(mic) && File.Exists(system));
        Assert.Equal((0, 0), await Program().ProcessUnfinishedAsync());
    }

    /// <summary>What a crash leaves on the disk.</summary>
    private string CopyOfOpen(string path)
    {
        var left = Path.Combine(_folder, "left.wav");
        using var open = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var copy = File.Create(left);
        open.CopyTo(copy);
        return left;
    }
}
