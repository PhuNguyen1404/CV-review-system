using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CvReview.Api.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.Email).HasMaxLength(254);
        builder.Property(u => u.FullName).HasMaxLength(200);
        builder.Property(u => u.PasswordHash).HasMaxLength(500);
        builder.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
        // Sentinel true: EF sends an explicit false on insert instead of leaving it to the database default.
        // EF Core 10 already infers this sentinel from HasDefaultValue(true); stated so it does not hang on that.
        builder.Property(u => u.IsActive).HasDefaultValue(true).HasSentinel(true);
        // Npgsql maps a uint row version to the xmin system column: parallel wrong passwords are all counted.
        builder.Property(u => u.Version).IsRowVersion();
        builder.HasIndex(u => u.Email).IsUnique();
    }
}
