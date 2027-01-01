using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CvReview.Api.Data.Configurations;

public sealed class ApplicationConfiguration : IEntityTypeConfiguration<Application>
{
    public void Configure(EntityTypeBuilder<Application> builder)
    {
        builder.Property(a => a.Title).HasMaxLength(Application.MaxTitleLength);
        builder.Property(a => a.FormData).HasColumnType("jsonb");
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);

        // Npgsql maps a uint row version to the xmin system column.
        builder.Property(a => a.Version).IsRowVersion();

        builder.HasOne<User>().WithMany().HasForeignKey(a => a.ApplicantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.AssigneeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkflowStep>().WithMany().HasForeignKey(a => a.CurrentStepId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationType>()
            .WithMany()
            .HasForeignKey(a => a.ApplicationTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Documents)
            .WithOne()
            .HasForeignKey(d => d.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Documents).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(a => new { a.Status, a.CurrentStepId });
        builder.HasIndex(a => a.ApplicantId);
    }
}
