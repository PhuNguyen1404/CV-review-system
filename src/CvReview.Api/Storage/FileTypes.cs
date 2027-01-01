using System.Diagnostics.CodeAnalysis;

namespace CvReview.Api.Storage;

public sealed record FileTypeInfo(string Extension, string ContentType, byte[][] Signatures);

// The only place that defines which file types may be uploaded (C-26).
public static class FileTypes
{
    public const int HeaderBytes = 8;

    private static readonly FileTypeInfo[] All =
    [
        new(".pdf", "application/pdf", [[0x25, 0x50, 0x44, 0x46, 0x2D]]),
        new(".png", "image/png", [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]]),
        new(".jpg", "image/jpeg", [[0xFF, 0xD8, 0xFF]]),
        new(".jpeg", "image/jpeg", [[0xFF, 0xD8, 0xFF]]),
        new(".docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", [[0x50, 0x4B, 0x03, 0x04]]),
    ];

    public static bool TryGet(string extension, [NotNullWhen(true)] out FileTypeInfo? info)
    {
        info = null;
        if (string.IsNullOrEmpty(extension) || extension[0] != '.')
        {
            return false;
        }

        foreach (var candidate in All)
        {
            if (string.Equals(candidate.Extension, extension, StringComparison.OrdinalIgnoreCase))
            {
                info = candidate;
                return true;
            }
        }

        return false;
    }

    public static bool MatchesSignature(FileTypeInfo info, ReadOnlySpan<byte> header)
    {
        foreach (var signature in info.Signatures)
        {
            if (header.Length >= signature.Length && header[..signature.Length].SequenceEqual(signature.AsSpan()))
            {
                return true;
            }
        }

        return false;
    }
}
