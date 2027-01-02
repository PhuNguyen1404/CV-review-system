namespace CvReview.Domain.Tests;

public sealed class UserLockoutTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Quarter = TimeSpan.FromMinutes(15);
    private static readonly LockoutPolicy Policy = new(5, Quarter, Quarter);

    private static User NewUser() => new("student@example.edu", "Student", "hash", UserRole.Student, Now);

    private static User UserWithFailures(int count)
    {
        var user = NewUser();
        for (var i = 0; i < count; i++)
        {
            user.RecordFailedLogin(Now.AddSeconds(i), Policy);
        }

        return user;
    }

    [Fact]
    public void Failures_below_the_threshold_are_counted_without_locking()
    {
        var user = NewUser();

        for (var i = 0; i < 4; i++)
        {
            Assert.False(user.RecordFailedLogin(Now.AddSeconds(i), Policy));
        }

        Assert.Equal(4, user.FailedLoginCount);
        Assert.Equal(Now, user.FirstFailedLoginAt);
        Assert.Null(user.LockedUntil);
    }

    [Fact]
    public void The_fifth_failure_in_the_window_locks_the_account()
    {
        var user = UserWithFailures(4);
        var at = Now.AddMinutes(1);

        Assert.True(user.RecordFailedLogin(at, Policy));

        Assert.Equal(at + Quarter, user.LockedUntil);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.FirstFailedLoginAt);
    }

    [Fact]
    public void A_failure_after_the_window_starts_a_new_count()
    {
        var user = UserWithFailures(4);

        Assert.False(user.RecordFailedLogin(Now + Quarter, Policy));

        Assert.Equal(1, user.FailedLoginCount);
        Assert.Equal(Now + Quarter, user.FirstFailedLoginAt);
        Assert.Null(user.LockedUntil);
    }

    [Fact]
    public void The_lockout_ends_exactly_at_LockedUntil()
    {
        var user = UserWithFailures(5);
        var until = user.LockedUntil!.Value;

        Assert.True(user.IsLockedOut(until.AddTicks(-1)));
        Assert.False(user.IsLockedOut(until));
    }

    [Fact]
    public void A_successful_login_resets_the_count_and_keeps_authentication_state()
    {
        var user = UserWithFailures(3);

        user.RecordSuccessfulLogin();

        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.FirstFailedLoginAt);
        Assert.Null(user.LockedUntil);
        Assert.Equal(0, user.AuthVersion);
    }

    [Fact]
    public void A_successful_login_clears_a_past_lockout()
    {
        var user = UserWithFailures(5);

        user.RecordSuccessfulLogin();

        Assert.Null(user.LockedUntil);
        Assert.Equal(0, user.AuthVersion);
    }

    [Fact]
    public void A_failure_during_the_lockout_changes_nothing()
    {
        var user = UserWithFailures(5);
        var until = user.LockedUntil!.Value;

        Assert.False(user.RecordFailedLogin(until.AddMinutes(-1), Policy));

        Assert.Equal(until, user.LockedUntil);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.FirstFailedLoginAt);
    }

    [Theory]
    [InlineData(0, 15, 15)]
    [InlineData(5, 0, 15)]
    [InlineData(5, 15, 0)]
    [InlineData(5, -1, 15)]
    [InlineData(5, 15, -1)]
    public void A_policy_out_of_range_is_rejected(int attempts, int windowMinutes, int lockoutMinutes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LockoutPolicy(
            attempts, TimeSpan.FromMinutes(windowMinutes), TimeSpan.FromMinutes(lockoutMinutes)));
    }
}
