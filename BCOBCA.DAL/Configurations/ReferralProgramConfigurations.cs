using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class ReferralPeriodConfiguration : IEntityTypeConfiguration<ReferralPeriod>
{
    public void Configure(EntityTypeBuilder<ReferralPeriod> b)
    {
        b.ToTable("ReferralPeriods"); b.HasKey(x => x.Id);
        b.Property(x => x.Month).HasMaxLength(7); b.Property(x => x.PeriodType).HasMaxLength(20).HasDefaultValue("LEGACY_MONTHLY");
        b.HasIndex(x => new { x.PeriodType, x.Month }).IsUnique();
        b.HasOne<ReferralPeriod>().WithMany().HasForeignKey(x => x.ParentAnnualId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Status).HasMaxLength(20); b.Property(x => x.ConfigurationJson).HasColumnType("jsonb");
        b.Property(x => x.VoucherSnapshotsJson).HasColumnType("jsonb");
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.ToTable(t => t.HasCheckConstraint("CK_ReferralPeriods_Range", "\"StartsAt\" < \"EndsAt\""));
    }
}
public sealed class ReferralParticipantConfiguration : IEntityTypeConfiguration<ReferralParticipant>
{
    public void Configure(EntityTypeBuilder<ReferralParticipant> b)
    {
        b.ToTable("ReferralParticipants"); b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.PeriodId, x.UserId }).IsUnique();
        b.HasOne<ReferralPeriod>().WithMany().HasForeignKey(x => x.PeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class ReferralResultConfiguration : IEntityTypeConfiguration<ReferralResult>
{
    public void Configure(EntityTypeBuilder<ReferralResult> b)
    {
        b.ToTable("ReferralResults"); b.HasKey(x => x.Id); b.HasIndex(x => new { x.PeriodId, x.UserId }).IsUnique();
        b.HasIndex(x => new { x.PeriodId, x.Position }).IsUnique(); b.Property(x => x.SnapshotJson).HasColumnType("jsonb");
        b.HasOne<ReferralPeriod>().WithMany().HasForeignKey(x => x.PeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class ReferralRewardGrantConfiguration : IEntityTypeConfiguration<ReferralRewardGrant>
{
    public void Configure(EntityTypeBuilder<ReferralRewardGrant> b)
    {
        b.ToTable("ReferralRewardGrants"); b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.PeriodId, x.UserId, x.Type }).IsUnique(); b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.Property(x => x.Type).HasMaxLength(20); b.Property(x => x.Status).HasMaxLength(20); b.Property(x => x.Error).HasMaxLength(1000);
        b.Property(x => x.RewardJson).HasColumnType("jsonb"); b.Property(x => x.VoucherSnapshotJson).HasColumnType("jsonb");
        b.HasOne<ReferralPeriod>().WithMany().HasForeignKey(x => x.PeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ReferralResult>().WithMany().HasForeignKey(x => x.ResultId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Voucher>().WithMany().HasForeignKey(x => x.VoucherTemplateId).OnDelete(DeleteBehavior.Restrict);
    }
}
