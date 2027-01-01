using System.Text.Json;
using CvReview.Api.Features.Applications;
using CvReview.Domain;

namespace CvReview.Api.Tests.Applications;

public sealed class FormDataInputTests
{
    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    [Theory]
    [InlineData("""{"a":"\u0000"}""")]
    [InlineData("""{"a":{"b":["x","y\u0000z"]}}""")]
    [InlineData("""{"a\u0000":1}""")]
    public void Nul_character_anywhere_is_invalid_input(string json)
    {
        var error = Assert.Throws<DomainException>(() => FormDataInput.ToJsonText(Parse(json)));

        Assert.Equal(DomainErrors.InvalidInput, error.Code);
    }

    [Fact]
    public void Escaped_backslash_before_u0000_is_kept()
    {
        const string json = """{"a":"\\u0000"}""";

        Assert.Equal(json, FormDataInput.ToJsonText(Parse(json)));
    }
}
