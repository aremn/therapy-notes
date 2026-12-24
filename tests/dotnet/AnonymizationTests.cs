using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;
using Xunit;

public class AnonymizationTests
{
    [Theory]
    [InlineData("PER", "Иван Петров", "[PERSON_1]")]
    [InlineData("ORG", "Ромашка", "[ORG_1]")]
    [InlineData("LOC", "Казань", "[LOC_1]")]
    [InlineData("EMAIL", "ivan@example.com", "[EMAIL_1]")]
    [InlineData("PHONE", "+7 912 345-67-89", "[PHONE_1]")]
    [InlineData("URL", "https://example.com/ivan", "[URL_1]")]
    [InlineData("DATE", "12 марта 1990", "[DATE_1]")]
    [InlineData("ADDRESS", "улица Ленина дом 5", "[ADDRESS_1]")]
    public void Every_tag_kind_is_replaced(string kind, string original, string expected)
    {
        var mapping = new AnonymizationService.Mapping();

        var result = AnonymizationService.ReplaceTags($"до [{kind}: {original}] после", mapping);

        Assert.Equal($"до {expected} после", result);
        Assert.Single(mapping.Map);
    }

    [Fact]
    public void Repeated_value_keeps_one_alias()
    {
        var mapping = new AnonymizationService.Mapping();

        var result = AnonymizationService.ReplaceTags("[PER: Анна] и [PER: Анна], [PER: Олег]", mapping);

        Assert.Equal("[PERSON_1] и [PERSON_1], [PERSON_2]", result);
    }

    [Fact]
    public void A_bracket_inside_an_address_does_not_end_the_tag()
    {
        var mapping = new AnonymizationService.Mapping();

        var result = AnonymizationService.ReplaceTags(@"[URL: https://a.org/?patient[id\]=847\\1] и [PER: Анна]", mapping);

        Assert.Equal("[URL_1] и [PERSON_1]", result);
        Assert.Equal(@"https://a.org/?patient[id]=847\1", mapping.Originals()["URL_1"]);
    }

    [Fact]
    public void An_alias_that_an_imported_text_already_has_is_not_given_to_somebody_else()
    {
        Assert.Equal("[PERSON_1] и [PERSON_2]", AnonymizationService.ReplaceTags("[PERSON_1] и [PER: Лёша]", new AnonymizationService.Mapping()));
    }

    [Fact]
    public void Question_uses_the_aliases_of_the_session()
    {
        var mapping = AnonymizationService.Mapping.FromAliases(new Dictionary<string, string> { ["PERSON_1"] = "Иван Петров", ["PERSON_2"] = "Анна" });

        Assert.Equal("Что [PERSON_1] говорил про [PERSON_2]?", AnonymizationService.ReplaceKnown("Что иван петров говорил про Анна?", mapping));
        Assert.Equal("[PERSON_3]", AnonymizationService.ReplaceTags("[PER: Олег]", mapping));
    }

    [Fact]
    public void A_short_name_keeps_the_full_one_and_is_not_taken_for_a_place()
    {
        var mapping = new AnonymizationService.Mapping();

        var result = AnonymizationService.ReplaceTags("[ADDRESS: улица Пушкина] [PER: Иван Петров] [PER: Иван] [PER: Пушкина]", mapping);

        Assert.Equal("[ADDRESS_1] [PERSON_1] [PERSON_1] [PERSON_2]", result);
        Assert.Equal(("Иван Петров", "улица Пушкина"), (mapping.Originals()["PERSON_1"], mapping.Originals()["ADDRESS_1"]));
        Assert.Equal("[PERSON_1] и петрович", AnonymizationService.ReplaceKnown("иван и петрович", AnonymizationService.Mapping.FromAliases(mapping.Originals())));
    }

    [Fact]
    public void Lost_line_stops_the_upload()
    {
        List<SpeakerSegment> segments = [new() { Speaker = "client", Text = "a" }, new() { Speaker = "therapist", Text = "b" }];

        Assert.Equal(["x", "y"], AnonymizationService.SplitByLine("x\ny", segments).Select(s => s.Text));
        Assert.Throws<InvalidOperationException>(() => AnonymizationService.SplitByLine("x", segments));
    }

    [Fact]
    public void Corrected_lines_return_to_their_segments_or_not_at_all()
    {
        List<SpeakerSegment> segments =
        [
            new() { Speaker = "therapist", Text = "привет", Start = 0, End = 2 },
            new() { Speaker = "client", Text = "нормально", Start = 3, End = 5 },
        ];

        var updated = UploadOrchestrator.TryApplyEnhancedTextToSegments("[0] therapist: Привет.\r\n[1] client: Нормально.", segments)!;

        Assert.Equal([("Привет.", 0.0), ("Нормально.", 3.0)], updated.Select(s => (s.Text, s.Start)));
        Assert.Null(UploadOrchestrator.TryApplyEnhancedTextToSegments("therapist: Привет, нормально.", segments));
        Assert.Null(UploadOrchestrator.TryApplyEnhancedTextToSegments("therapist:\nclient: Нормально.", segments));
        Assert.Null(UploadOrchestrator.TryApplyEnhancedTextToSegments("client: Привет.\nclient: Нормально.", segments));
    }

    [Fact]
    public void Short_answers_that_repeat_in_an_imported_text_are_kept()
    {
        var segments = UploadOrchestrator.ParseText("Терапевт: Спали?\nКлиент: Да.\nТерапевт: А вчера?\nКлиент: Да.");

        var merged = DiarizationService.MergeTimeline(
            segments.Where(s => s.Speaker == "therapist"), segments.Where(s => s.Speaker == "client"));

        Assert.Equal(["Спали?", "Да.", "А вчера?", "Да."], merged.Select(s => s.Text));
    }

    [Fact]
    public void The_same_answer_to_the_next_question_is_kept()
    {
        var merged = DiarizationService.MergeTimeline(
            [new() { Speaker = "therapist", Text = "вы уверены", Start = 0.5, End = 1.5 }],
            [new() { Speaker = "client", Text = "да", Start = 0, End = 0.3 }, new() { Speaker = "client", Text = "да", Start = 2, End = 2.08 }]);

        Assert.Equal(["да", "вы уверены", "да"], merged.Select(s => s.Text));
    }

    [Fact]
    public void Pause_starts_a_new_segment()
    {
        List<WordTimestamp> words = [new() { word = "да", start = 1, end = 1.4 }, new() { word = "конечно", start = 1.5, end = 2 }, new() { word = "нет", start = 900, end = 901 }];

        var segments = TranscriptionService.AggregateWordsToSegments(words, "client");

        Assert.Equal(["да конечно", "нет"], segments.Select(s => s.Text));
    }
}
