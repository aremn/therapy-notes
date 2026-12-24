using AudioRecorderTrayApp;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;
using Xunit;

public class TranscriptLinesTests
{
    [Fact]
    public void Lines_have_the_numbers_the_model_saw()
    {
        SpeakerSegment[] segments =
        [
            new() { Speaker = "therapist", Text = "Как неделя?", Start = 1 },
            new() { Speaker = "client", Text = "  ", Start = 2 },
            new() { Speaker = "client", Text = "Поссорилась с [PERSON_1].", Start = 65 }
        ];
        var numbered = DialogueFormatter.ToPlainText(segments).Split('\n');

        var lines = TranscriptLines.FromSegments(segments, new() { ["PERSON_1"] = "Анна" });

        Assert.Equal(numbered.Length, lines.Count);
        Assert.Equal([true, false], lines.Select(line => line.IsTherapist));
        Assert.Equal("Поссорилась с Анна.", lines[1].Text);
        Assert.Equal("01:05", lines[1].Time);
    }

    [Fact]
    public void Old_text_is_split_by_speaker()
    {
        var lines = TranscriptLines.FromText("Терапевт: \"Здравствуйте\"\r\n\r\nclient: Привет\nБез имени\nИ ещё", null);

        Assert.Equal(["Здравствуйте", "Привет", "Без имени", "И ещё"], lines.Select(line => line.Text));
        Assert.Equal([true, false, true, false], lines.Select(line => line.IsTherapist));
    }

    [Theory]
    [InlineData("[12]", "Работа", 12)]
    [InlineData(" 12 ", "Работа", 12)]
    [InlineData("[3]-[5]", "Работа", 3)]
    [InlineData("", "[4] Работа", 4)]
    [InlineData("10:25", "Работа", null)]
    public void Topic_points_to_a_line(string timestamp, string topic, int? expected) =>
        Assert.Equal(expected, TranscriptLines.LineNumber(new KeyTopic { Timestamp = timestamp, Topic = topic }));
}
