using CvReview.Domain;

namespace CvReview.Domain.Tests;

public sealed class UserAuthStateTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [Fact]
    public void ChangingRole_invalidates_existing_authentication_state()
    {
        var user = new User("student@example.edu", "Student", "hash", UserRole.Student, Now);

        user.ChangeRole(UserRole.Lecturer);

        Assert.Equal(UserRole.Lecturer, user.Role);
        Assert.Equal(1, user.AuthVersion);
        Assert.True(user.IsActive);
    }

    [Fact]
    public void Deactivating_and_reactivating_invalidates_authentication_state_once_per_change()
    {
        var user = new User("student@example.edu", "Student", "hash", UserRole.Student, Now);

        user.Deactivate();
        user.Deactivate();
        Assert.False(user.IsActive);
        Assert.Equal(1, user.AuthVersion);

        user.Activate();
        user.Activate();
        Assert.True(user.IsActive);
        Assert.Equal(2, user.AuthVersion);
    }

    [Fact]
    public void Changing_password_invalidates_existing_authentication_state()
    {
        var user = new User("student@example.edu", "Student", "old-hash", UserRole.Student, Now);

        user.ChangePasswordHash("new-hash");

        Assert.Equal("new-hash", user.PasswordHash);
        Assert.Equal(1, user.AuthVersion);
    }

    // TC-27
    [Fact]
    public void Signing_out_everywhere_invalidates_existing_authentication_state()
    {
        var user = new User("student@example.edu", "Student", "hash", UserRole.Student, Now);
        user.Deactivate();
        user.Activate();

        user.SignOutEverywhere();

        Assert.Equal(3, user.AuthVersion);
        Assert.True(user.IsActive);
    }

    [Fact]
    public void Changing_role_to_the_same_role_keeps_authentication_state()
    {
        var user = new User("student@example.edu", "Student", "hash", UserRole.Student, Now);

        user.ChangeRole(UserRole.Student);

        Assert.Equal(UserRole.Student, user.Role);
        Assert.Equal(0, user.AuthVersion);
    }

    [Fact]
    public void Changing_role_to_an_undefined_value_is_rejected()
    {
        var user = new User("student@example.edu", "Student", "hash", UserRole.Student, Now);

        Assert.Throws<ArgumentOutOfRangeException>(() => user.ChangeRole((UserRole)999));
        Assert.Equal(UserRole.Student, user.Role);
        Assert.Equal(0, user.AuthVersion);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Changing_password_to_an_empty_hash_is_rejected(string hash)
    {
        var user = new User("student@example.edu", "Student", "old-hash", UserRole.Student, Now);

        Assert.Throws<ArgumentException>(() => user.ChangePasswordHash(hash));
        Assert.Equal("old-hash", user.PasswordHash);
        Assert.Equal(0, user.AuthVersion);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Setting_an_empty_initial_password_hash_is_rejected(string hash)
    {
        var user = new User("student@example.edu", "Student", "", UserRole.Student, Now);

        Assert.Throws<ArgumentException>(() => user.SetInitialPasswordHash(hash));
        Assert.Equal("", user.PasswordHash);
        Assert.Equal(0, user.AuthVersion);
    }
}
