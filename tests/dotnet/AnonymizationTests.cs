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
}
