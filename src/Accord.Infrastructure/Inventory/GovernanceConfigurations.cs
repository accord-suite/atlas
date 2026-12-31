using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accord.Infrastructure.Inventory;

internal sealed class AttestationCampaignConfiguration : IEntityTypeConfiguration<AttestationCampaign>
{
    public void Configure(EntityTypeBuilder<AttestationCampaign> entity)
    {
        entity.ToTable("attestation_campaigns");
        entity.HasKey(c => c.Id);
        entity.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(c => c.Title).HasColumnName("title").HasMaxLength(160);
        entity.Property(c => c.OrgUnitId).HasColumnName("org_unit_id");
        entity.Property(c => c.DueDate).HasColumnName("due_date");
        entity.Property(c => c.CreatedByUserId).HasColumnName("created_by_user_id");
        entity.Property(c => c.CreatedAt).HasColumnName("created_at");
        entity.HasOne<User>().WithMany().HasForeignKey(c => c.CreatedByUserId);
        entity.HasOne<OrgUnit>().WithMany().HasForeignKey(c => c.OrgUnitId);
    }
}

internal sealed class AttestationReviewConfiguration : IEntityTypeConfiguration<AttestationReview>
{
    public void Configure(EntityTypeBuilder<AttestationReview> entity)
    {
        entity.ToTable("attestation_reviews", table =>
            table.HasCheckConstraint("ck_attestation_response", """
                (decision IS NULL AND reviewed_at IS NULL AND reviewed_by_user_id IS NULL AND comments IS NULL)
                OR (decision IS NOT NULL AND decision IN ('ConfirmedAccurate', 'NeedsUpdate', 'RecommendRetire')
                    AND reviewed_at IS NOT NULL AND reviewed_by_user_id IS NOT NULL)
                """));
        entity.HasKey(r => new { r.CampaignId, r.NodeId });
        entity.Property(r => r.CampaignId).HasColumnName("campaign_id");
        entity.Property(r => r.NodeId).HasColumnName("node_id");
        entity.Property(r => r.Decision).HasColumnName("decision").HasMaxLength(32);
        entity.Property(r => r.Comments).HasColumnName("comments").HasMaxLength(1000);
        entity.Property(r => r.ReviewedByUserId).HasColumnName("reviewed_by_user_id");
        entity.Property(r => r.ReviewedAt).HasColumnName("reviewed_at");
        entity.HasOne<AttestationCampaign>().WithMany().HasForeignKey(r => r.CampaignId);
        entity.HasOne<Node>().WithMany().HasForeignKey(r => r.NodeId);
        entity.HasOne<User>().WithMany().HasForeignKey(r => r.ReviewedByUserId);
    }
}
