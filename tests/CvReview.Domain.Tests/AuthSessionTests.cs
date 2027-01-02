using CvReview.Domain;

namespace CvReview.Domain.Tests;

public sealed class AuthSessionTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    private static readonly string H1 = new('1', 64);
    private static readonly string H2 = new('2', 64);
    private static readonly string H3 = new('3', 64);

    private static AuthSession StartSession() => AuthSession.Start(7, 3, Now, Lifetime, H1);

    // TC-20
    [Fact]
    public void Start_creates_a_usable_session_with_one_unused_token()
    {
        var session = StartSession();

        Assert.NotEqual(Guid.Empty, session.Id);
        Assert.Equal(7, session.UserId);
        Assert.Equal(3, session.AuthVersion);
        Assert.Equal(Now, session.CreatedAt);
        Assert.Equal(Now + Lifetime, session.ExpiresAt);
        Assert.Null(session.LastRefreshedAt);
        Assert.Null(session.RevokedAt);
        Assert.True(session.IsUsable(Now));

        var token = Assert.Single(session.Tokens);
        Assert.Equal(session.Id, token.SessionId);
        Assert.Equal(H1, token.TokenHash);
        Assert.Equal(Now, token.CreatedAt);
        Assert.Null(token.ConsumedAt);
    }

    // TC-20
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Start_rejects_a_lifetime_that_is_not_positive(int ticks)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AuthSession.Start(7, 3, Now, TimeSpan.FromTicks(ticks), H1));
    }

    // TC-20
    [Theory]
    [InlineData("")]
    [InlineData("h1")]
    [InlineData("111111111111111111111111111111111111111111111111111111111111111")]
    [InlineData("11111111111111111111111111111111111111111111111111111111111111111")]
    [InlineData("g111111111111111111111111111111111111111111111111111111111111111")]
    public void Start_rejects_a_token_hash_that_is_not_64_hex_characters(string hash)
    {
        Assert.Throws<ArgumentException>(() => AuthSession.Start(7, 3, Now, Lifetime, hash));
    }

    // TC-21
    [Fact]
    public void Rotate_consumes_the_presented_token_and_adds_the_new_one()
    {
        var session = StartSession();
        var later = Now.AddHours(1);

        var result = session.Rotate(H1, H2, later);

        Assert.Equal(RotationResult.Rotated, result);
        Assert.Equal(2, session.Tokens.Count);
        Assert.Equal(later, session.Tokens.Single(t => t.TokenHash == H1).ConsumedAt);
        var next = session.Tokens.Single(t => t.TokenHash == H2);
        Assert.Null(next.ConsumedAt);
        Assert.Equal(later, next.CreatedAt);
        Assert.Equal(session.Id, next.SessionId);
        Assert.Equal(later, session.LastRefreshedAt);
        Assert.Equal(Now + Lifetime, session.ExpiresAt);
    }

    // TC-21
    [Fact]
    public void Rotate_with_a_malformed_new_hash_changes_nothing()
    {
        var session = StartSession();

        Assert.Throws<ArgumentException>(() => session.Rotate(H1, "raw-token", Now));

        Assert.Null(Assert.Single(session.Tokens).ConsumedAt);
        Assert.Null(session.LastRefreshedAt);
    }

    // TC-22
    [Fact]
    public void Rotate_with_a_used_token_revokes_the_session()
    {
        var session = StartSession();
        session.Rotate(H1, H2, Now.AddHours(1));
        var reusedAt = Now.AddHours(2);

        var result = session.Rotate(H1, H3, reusedAt);

        Assert.Equal(RotationResult.ReuseDetected, result);
        Assert.Equal(SessionRevokeReasons.ReuseDetected, session.RevokedReason);
        Assert.Equal(reusedAt, session.RevokedAt);
        Assert.Equal(new[] { H1, H2 }, session.Tokens.Select(t => t.TokenHash));

        Assert.Equal(RotationResult.Unusable, session.Rotate(H2, H3, reusedAt.AddMinutes(1)));
        Assert.Null(session.Tokens.Single(t => t.TokenHash == H2).ConsumedAt);
        Assert.Equal(2, session.Tokens.Count);
    }

    // TC-23
    [Fact]
    public void Session_is_unusable_from_its_expiry_on()
    {
        var session = StartSession();

        Assert.True(session.IsUsable(session.ExpiresAt.AddTicks(-1)));
        Assert.False(session.IsUsable(session.ExpiresAt));
        Assert.Equal(RotationResult.Unusable, session.Rotate(H1, H2, session.ExpiresAt));
        Assert.Null(Assert.Single(session.Tokens).ConsumedAt);
        Assert.Null(session.LastRefreshedAt);
        Assert.Null(session.RevokedAt);
    }

    // TC-23
    [Fact]
    public void Revoked_session_is_unusable()
    {
        var session = StartSession();

        session.Revoke(SessionRevokeReasons.Logout, Now);

        Assert.False(session.IsUsable(Now));
        Assert.Equal(RotationResult.Unusable, session.Rotate(H1, H2, Now));
        Assert.Null(Assert.Single(session.Tokens).ConsumedAt);
        Assert.Null(session.LastRefreshedAt);
    }

    // TC-24
    [Fact]
    public void Revoking_again_keeps_the_first_reason_and_time()
    {
        var session = StartSession();
        var first = Now.AddHours(1);
        session.Revoke(SessionRevokeReasons.Logout, first);

        session.Revoke(SessionRevokeReasons.LogoutAll, Now.AddHours(2));

        Assert.Equal(SessionRevokeReasons.Logout, session.RevokedReason);
        Assert.Equal(first, session.RevokedAt);
    }

    // TC-24
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Revoke_rejects_an_empty_reason(string reason)
    {
        var session = StartSession();

        Assert.Throws<ArgumentException>(() => session.Revoke(reason, Now));
        Assert.Null(session.RevokedAt);
    }

    // TC-25
    [Fact]
    public void Rotate_rejects_a_hash_from_outside_the_session()
    {
        var session = StartSession();

        Assert.Throws<ArgumentException>(() => session.Rotate(H3, H2, Now));

        Assert.Null(Assert.Single(session.Tokens).ConsumedAt);
        Assert.Null(session.RevokedAt);
    }
}
