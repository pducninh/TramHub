using TramHub.Core.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TramHub.Infrastructure.Shared;

/// <summary>Đánh giá trạm (mỗi khách một đánh giá / trạm).</summary>
internal sealed class ReviewModel : IEntityTypeConfiguration<StationReview>
{
    public void Configure(EntityTypeBuilder<StationReview> e)
    {
        e.Property(x => x.NhanXet).HasMaxLength(ReviewRules.MaxNhanXet);
        e.Property(x => x.PhanHoi).HasMaxLength(ReviewRules.MaxNhanXet);
        e.HasIndex(x => new { x.StationId, x.CustomerId }).IsUnique();
        e.HasIndex(x => new { x.TenantId, x.TaoLuc });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
    }
}
