namespace CvReview.Domain;

/// <summary>Why a session was revoked, as stored.</summary>
public static class SessionRevokeReasons
{
    public const string Logout = "logout";
    public const string LogoutAll = "logout_all";
    public const string ReuseDetected = "reuse_detected";
    public const string AuthStateChanged = "auth_state_changed";
    public const string SessionLimit = "session_limit";
}

public enum RotationResult
{
    Rotated,
    ReuseDetected,
    Unusable,
}

/// <summary>One login. Its refresh tokens are single use; presenting a used one revokes the session.</summary>
public sealed class AuthSession
{
    private readonly List<RefreshToken> _tokens = [];

    public Guid Id { get; private set; }
    public long UserId { get; private set; }

    // The user's AuthVersion at login time.
    public long AuthVersion { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    // Absolute: rotation does not move it.
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? LastRefreshedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? RevokedReason { get; private set; }

    // Concurrency token, set by the database.
    public uint Version { get; private set; }

    public IReadOnlyList<RefreshToken> Tokens => _tokens;

    // For EF Core materialization.
    private AuthSession()
    {
    }

    public static AuthSession Start(
        long userId, long authVersion, DateTimeOffset now, TimeSpan lifetime, string firstTokenHash)
    {
        if (lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lifetime));
        }

        var session = new AuthSession
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            AuthVersion = authVersion,
            CreatedAt = now,
            ExpiresAt = now + lifetime,
        };
        session._tokens.Add(new RefreshToken(session.Id, firstTokenHash, now));
        return session;
    }

    public bool IsUsable(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    /// <summary>Exchanges the presented token for a new one.</summary>
    /// <remarks>
    /// Only looks at the tokens that are loaded: a caller reading the session from the database has to
    /// <c>Include(s =&gt; s.Tokens)</c>.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The presented hash is not one of this session's tokens, or the new hash is malformed.
    /// </exception>
    public RotationResult Rotate(string presentedHash, string newTokenHash, DateTimeOffset now)
    {
        if (!IsUsable(now))
        {
            return RotationResult.Unusable;
        }

        var presented = _tokens.SingleOrDefault(t => t.TokenHash == presentedHash)
            ?? throw new ArgumentException("The token does not belong to this session.", nameof(presentedHash));

        if (presented.ConsumedAt is not null)
        {
            Revoke(SessionRevokeReasons.ReuseDetected, now);
            return RotationResult.ReuseDetected;
        }

        // Created first: a malformed new hash must leave the presented token unconsumed.
        var next = new RefreshToken(Id, newTokenHash, now);
        presented.Consume(now);
        _tokens.Add(next);
        LastRefreshedAt = now;
        return RotationResult.Rotated;
    }

    /// <summary>Revokes the session. The first reason and time are kept.</summary>
    public void Revoke(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (RevokedAt is not null)
        {
            return;
        }

        RevokedAt = now;
        RevokedReason = reason;
    }
}
