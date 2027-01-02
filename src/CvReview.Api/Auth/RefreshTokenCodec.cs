using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace CvReview.Api.Auth;

/// <summary>Creates refresh tokens and the hashes under which they are stored.</summary>
public static class RefreshTokenCodec
{
    private const int TokenBytes = 32;

    // 32 bytes in base64url without padding.
    private const int TokenLength = 43;

    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    // A fast hash is enough: the token has 256 random bits.
    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static bool LooksValid([NotNullWhen(true)] string? token) =>
        token is { Length: TokenLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
