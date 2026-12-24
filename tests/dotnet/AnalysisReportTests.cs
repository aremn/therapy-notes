using System.Text.Json;
using AudioRecorderTrayApp;
using AudioRecorderTrayApp.Services;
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

    [Fact]
    public void Missing_lists_are_empty()
    {
        var report = JsonSerializer.Deserialize<AnalysisReport>("""{"client_analysis": {"modes": null}}""");

        Assert.Empty(report!.ClientAnalysis!.Modes);
    }

    [Fact]
    public void Report_shows_names_instead_of_aliases()
    {
        const string json = """{"summary": "Ссора с [PERSON_1] и [PERSON_10].", "client_analysis": {"modes": ["Страх перед [PERSON_1]"]}}""";
        var names = new Dictionary<string, string> { ["PERSON_1"] = "Иван \"Ваня\" Петров", ["PERSON_10"] = "Анна" };

        var report = AnalysisReports.Parse(json, names)!;

        Assert.Equal("Ссора с Иван \"Ваня\" Петров и Анна.", report.Summary);
        Assert.Equal(["Страх перед Иван \"Ваня\" Петров"], report.ClientAnalysis!.Modes);
    }
}
