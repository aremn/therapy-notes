using System.Diagnostics;
using System.IO;
using AudioRecorderTrayApp;
using AudioRecorderTrayApp.Core;
using Xunit;

public class ReliabilityTests
{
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

    [Theory]
    [InlineData("echo text", "text")]
    [InlineData("echo text& exit 1", null)]
    [InlineData("ping -n 30 127.0.0.1", null)]
    public async Task Enhancer_that_fails_or_hangs_returns_nothing(string command, string? expected)
    {
        var start = new ProcessStartInfo("cmd.exe", $"/c {command}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        var watch = Stopwatch.StartNew();

        Assert.Equal(expected, await TextEnhancementService.RunAsync(start, TimeSpan.FromSeconds(2)));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15));
    }
}
