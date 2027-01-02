using CvReview.Api.Auth;

namespace CvReview.Api.Tests.Auth;

public sealed class RefreshTokenCodecTests
{
    // TC-26
    [Fact]
    public void NewToken_is_43_base64url_characters_and_does_not_repeat()
    {
        var tokens = Enumerable.Range(0, 1000).Select(_ => RefreshTokenCodec.NewToken()).ToList();

        Assert.All(tokens, token => Assert.Matches("^[A-Za-z0-9_-]{43}$", token));
        Assert.All(tokens, token => Assert.True(RefreshTokenCodec.LooksValid(token)));
        Assert.Equal(tokens.Count, tokens.Distinct().Count());
    }

    // TC-26
    [Fact]
    public void Hash_is_lowercase_hex_SHA256()
    {
        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            RefreshTokenCodec.Hash("abc"));
    }

    // TC-26
    [Theory]
    [InlineData(42, false)]
    [InlineData(43, true)]
    [InlineData(44, false)]
    public void LooksValid_requires_exactly_43_characters(int length, bool expected)
    {
        Assert.Equal(expected, RefreshTokenCodec.LooksValid(new string('a', length)));
    }

    // TC-26
    [Theory]
    [InlineData('+')]
    [InlineData('/')]
    [InlineData('=')]
    [InlineData(' ')]
    [InlineData('é')]
    public void LooksValid_rejects_a_character_outside_base64url(char character)
    {
        Assert.False(RefreshTokenCodec.LooksValid(new string('a', 42) + character));
    }

    // TC-26
    [Fact]
    public void LooksValid_rejects_null()
    {
        Assert.False(RefreshTokenCodec.LooksValid(null));
    }
}
