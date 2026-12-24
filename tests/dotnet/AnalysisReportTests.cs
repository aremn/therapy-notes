using System.Text.Json;
using AudioRecorderTrayApp;
using Xunit;

public class AnalysisReportTests
{
    [Theory]
    [InlineData("0.6", 0.6)]
    [InlineData("\"0.6\"", 0.6)]
    [InlineData("60", null)]
    [InlineData("\"mostly the client\"", null)]
    [InlineData("null", null)]
    [InlineData("{}", null)]
    public void Unclear_speech_balance_is_not_shown_as_a_number(string json, double? expected)
    {
        var report = JsonSerializer.Deserialize<AnalysisReport>($$"""{"speech_balance_ratio": {{json}}}""");

        Assert.Equal(expected, report!.SpeechBalanceRatio);
    }
}
