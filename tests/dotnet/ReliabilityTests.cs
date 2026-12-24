using System.Diagnostics;
using System.IO;
using AudioRecorderTrayApp;
using AudioRecorderTrayApp.Core;
using AudioRecorderTrayApp.Services;
using NAudio.Wave;
using Xunit;

public class ReliabilityTests
{
    [Fact]
    public void Another_account_does_not_get_the_key_of_the_first_one()
    {
        var saved = Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect([1, 2, 3], null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
        var settings = new AppConfiguration { ProtectedClientKey = saved };

        Assert.Equal([1, 2, 3], AppSettings.ReadClientKey(settings, "anna"));
        Assert.Null(AppSettings.ReadClientKey(settings, "oleg"));
        Assert.Equal([1, 2, 3], AppSettings.ReadClientKey(settings, "anna"));
    }

    [Fact]
    public void Unreadable_settings_are_kept_for_recovery()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "settings.json");
            File.WriteAllText(path, "{\"ProtectedClientKey\": \"secret");

            Assert.Null(AppSettings.Read(path).ProtectedClientKey);

            Assert.False(File.Exists(path));
            Assert.Contains("secret", File.ReadAllText(Assert.Single(Directory.GetFiles(folder.FullName, "*.broken"))));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static Task<string> Run(string command, CancellationToken ct = default) =>
        PythonService.RunAsync(new ProcessStartInfo("cmd.exe", $"/c {command}"), ct);

    [Fact]
    public async Task Script_output_is_returned_and_a_failure_tells_the_reason()
    {
        Assert.Equal("text", await Run("echo text"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Run("echo text& echo no model 1>&2& exit 3"));

        Assert.Contains("exit code 3: no model", error.Message);
    }

    [Fact]
    public async Task Cancelled_script_is_stopped()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run("ping -n 30 127.0.0.1", limit.Token));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    public void Recordings_are_converted_for_the_speech_model(int channels)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var source = Path.Combine(folder.FullName, "source.wav");
            var target = Path.Combine(folder.FullName, "target.wav");
            using (var writer = new WaveFileWriter(source, WaveFormat.CreateIeeeFloatWaveFormat(48000, channels)))
                writer.WriteSamples(Enumerable.Repeat(0.5f, 48000 * 2 * channels).ToArray(), 0, 48000 * 2 * channels);

            TranscriptionService.ConvertForModel(source, target);

            using var converted = new WaveFileReader(target);
            Assert.Equal((16000, 1, 16), (converted.WaveFormat.SampleRate, converted.WaveFormat.Channels, converted.WaveFormat.BitsPerSample));
            Assert.Equal(2.0, converted.TotalTime.TotalSeconds, 1);
            converted.Position = converted.Length / 4 * 2;
            Assert.Equal(0.5f, converted.ReadNextSampleFrame()[0], 0.01f);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
