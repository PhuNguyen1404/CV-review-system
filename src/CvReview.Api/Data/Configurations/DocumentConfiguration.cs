using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CvReview.Api.Data.Configurations;

public sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.Property(d => d.OriginalFileName).HasMaxLength(255);
        builder.Property(d => d.StoredFileName).HasMaxLength(64);
        builder.Property(d => d.ContentType).HasMaxLength(100);
        builder.HasIndex(d => d.StoredFileName).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.UploadedById).OnDelete(DeleteBehavior.Restrict);
    }
}
