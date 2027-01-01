using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CvReview.Api.Data.Configurations;

public sealed class ApplicationTypeConfiguration : IEntityTypeConfiguration<ApplicationType>
{
    public void Configure(EntityTypeBuilder<ApplicationType> builder)
    {
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Code).HasMaxLength(50);
        builder.Property(t => t.Name).HasMaxLength(100);
        builder.HasIndex(t => t.Code).IsUnique();
        builder.HasData(new ApplicationType(1, "SCHOLARSHIP", "Học bổng"));
    }
}
