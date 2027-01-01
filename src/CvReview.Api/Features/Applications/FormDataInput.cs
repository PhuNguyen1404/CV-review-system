using System.Text.Json;
using CvReview.Domain;

namespace CvReview.Api.Features.Applications;

public static class FormDataInput
{
    private const int MaxLength = 65_536;

    public static string ToJsonText(JsonElement? formData)
    {
        if (formData is not { ValueKind: JsonValueKind.Object } element)
        {
            throw new DomainException(DomainErrors.InvalidInput, "formData must be a JSON object.");
        }

        var text = element.GetRawText();
        if (text.Length > MaxLength)
        {
            throw new DomainException(DomainErrors.InvalidInput, "formData must not exceed 64 KB.");
        }

        // Valid JSON, but PostgreSQL jsonb refuses it (22P05).
        if (ContainsNul(element))
        {
            throw new DomainException(DomainErrors.InvalidInput, "formData must not contain the character U+0000.");
        }

        return text;
    }

    // On the decoded values: the raw text "\\u0000" is an escaped backslash, not a NUL.
    private static bool ContainsNul(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Any(p => p.Name.Contains('\0') || ContainsNul(p.Value)),
        JsonValueKind.Array => element.EnumerateArray().Any(ContainsNul),
        JsonValueKind.String => element.GetString()!.Contains('\0'),
        _ => false,
    };
}
