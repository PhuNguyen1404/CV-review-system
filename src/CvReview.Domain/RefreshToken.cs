namespace CvReview.Domain;

/// <summary>A refresh token of an <see cref="AuthSession"/>. Only its hash is kept.</summary>
public sealed class RefreshToken
{
    private const int HashLength = 64;

    public long Id { get; private set; }
    public Guid SessionId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }

    // For EF Core materialization.
    private RefreshToken()
    {
    }

    internal RefreshToken(Guid sessionId, string tokenHash, DateTimeOffset createdAt)
    {
        // The message leaves the value out: it may be a raw token passed by mistake.
        if (tokenHash is not { Length: HashLength } || !tokenHash.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException("A token hash is 64 hexadecimal characters.", nameof(tokenHash));
        }

        SessionId = sessionId;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
    }

    internal void Consume(DateTimeOffset now) => ConsumedAt = now;
}
