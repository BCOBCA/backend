using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class AffiliateSelectionConfiguration : IEntityTypeConfiguration<AffiliateSelection>
{
    public void Configure(EntityTypeBuilder<AffiliateSelection> b)
    {
        b.ToTable("AffiliateSelections"); b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.AffiliateProfileId, x.ProductId }).IsUnique();
        b.HasOne<AffiliateProfile>().WithMany().HasForeignKey(x => x.AffiliateProfileId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class AffiliateTrackingSessionConfiguration : IEntityTypeConfiguration<AffiliateTrackingSession>
{
    public void Configure(EntityTypeBuilder<AffiliateTrackingSession> b)
    {
        b.ToTable("AffiliateTrackingSessions"); b.HasKey(x => x.Id);
        b.Property(x => x.TokenHash).HasMaxLength(64); b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ExpiresAt);
    }
}
public sealed class AffiliateSponsorshipConfiguration : IEntityTypeConfiguration<AffiliateSponsorship>
{
    public void Configure(EntityTypeBuilder<AffiliateSponsorship> b)
    {
        b.ToTable("AffiliateSponsorships", t => t.HasCheckConstraint("CK_AffiliateSponsorships_Amounts",
            "\"Rate\" > 0 AND \"Rate\" <= 0.10 AND \"Budget\" >= 0 AND \"CommittedAmount\" >= 0 AND \"SettledAmount\" >= 0 AND \"CommittedAmount\" + \"SettledAmount\" <= \"Budget\" AND (\"PerOrderCap\" IS NULL OR \"PerOrderCap\" >= 0) AND \"EndsAt\" > \"StartsAt\""));
        b.HasKey(x => x.Id); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Description).HasMaxLength(2000);
        b.Property(x => x.Status).HasMaxLength(24); b.Property(x => x.Scope).HasMaxLength(16);
        b.Property(x => x.Rate).HasPrecision(7, 4);
        b.Property(x => x.Budget).HasPrecision(18, 2); b.Property(x => x.CommittedAmount).HasPrecision(18, 2);
        b.Property(x => x.SettledAmount).HasPrecision(18, 2); b.Property(x => x.ReleasedAmount).HasPrecision(18, 2);
        b.Property(x => x.PerOrderCap).HasPrecision(18, 2); b.Property(x => x.Version).IsRowVersion();
        b.HasIndex(x => new { x.Status, x.StartsAt, x.EndsAt });
    }
}
public sealed class AffiliateSponsorshipTargetConfiguration : IEntityTypeConfiguration<AffiliateSponsorshipTarget>
{
    public void Configure(EntityTypeBuilder<AffiliateSponsorshipTarget> b)
    {
        b.ToTable("AffiliateSponsorshipTargets", t => t.HasCheckConstraint("CK_AffiliateSponsorshipTargets_OneTarget",
            "num_nonnulls(\"ProductId\", \"StoreId\", \"CategoryId\") = 1")); b.HasKey(x => x.Id);
        b.HasOne<AffiliateSponsorship>().WithMany().HasForeignKey(x => x.SponsorshipId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.SponsorshipId, x.ProductId }).IsUnique();
        b.HasIndex(x => new { x.SponsorshipId, x.StoreId }).IsUnique();
        b.HasIndex(x => new { x.SponsorshipId, x.CategoryId }).IsUnique();
    }
}
public sealed class AffiliateBudgetEntryConfiguration : IEntityTypeConfiguration<AffiliateBudgetEntry>
{
    public void Configure(EntityTypeBuilder<AffiliateBudgetEntry> b)
    {
        b.ToTable("AffiliateBudgetEntries", t => t.HasCheckConstraint("CK_AffiliateBudgetEntries_Amount", "\"Amount\" >= 0"));
        b.HasKey(x => x.Id); b.Property(x => x.Type).HasMaxLength(24); b.Property(x => x.Reference).HasMaxLength(160);
        b.Property(x => x.Amount).HasPrecision(18, 2); b.HasIndex(x => x.Reference).IsUnique();
        b.HasOne<AffiliateSponsorship>().WithMany().HasForeignKey(x => x.SponsorshipId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OrderItem>().WithMany().HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.SponsorshipId, x.OrderItemId });
    }
}
