using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CvReview.Api.Data.Configurations;

public sealed class WorkflowStepConfiguration : IEntityTypeConfiguration<WorkflowStep>
{
    public void Configure(EntityTypeBuilder<WorkflowStep> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(100);
        builder.Property(s => s.RequiredRole).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(s => new { s.ApplicationTypeId, s.StepOrder }).IsUnique();
        builder.HasOne<ApplicationType>()
            .WithMany()
            .HasForeignKey(s => s.ApplicationTypeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasData(
            new WorkflowStep(1, 1, 1, "Giảng viên duyệt", UserRole.Lecturer),
            new WorkflowStep(2, 1, 2, "Trưởng khoa duyệt", UserRole.Dean));
    }
}
