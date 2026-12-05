using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class AffiliateReferralConfiguration : IEntityTypeConfiguration<AffiliateReferral>
{
    public void Configure(EntityTypeBuilder<AffiliateReferral> builder)
    {
        builder.ToTable("AffiliateReferrals");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ReferrerUserId).HasColumnType("uuid").IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ReferrerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.ReferredUserId).HasColumnType("uuid").IsRequired();
        builder.HasIndex(x => x.ReferredUserId).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ReferredUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.ReferralCode).HasColumnType("varchar(40)").IsRequired();
        builder.Property(x => x.Status).HasColumnType("varchar(20)").IsRequired();
        builder.Property(x => x.QualifiedOrderAmount).HasPrecision(18, 2);
        builder.Property(x => x.QualifiedAt).HasColumnType("timestamptz");
        builder.Property(x => x.CreatedAt).HasColumnType("timestamptz").IsRequired();
        builder.Property(x => x.RegistrationDeviceId).HasMaxLength(128);
        builder.Property(x => x.RegistrationIpAddress).HasMaxLength(45);
        builder.Property(x => x.RegistrationPlatform).HasMaxLength(40);
        builder.Property(x => x.RegistrationOs).HasMaxLength(100);
        builder.Property(x => x.ReviewReason).HasMaxLength(1000).HasDefaultValue("");
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.QualifiedOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ReferralPeriod>().WithMany().HasForeignKey(x => x.QualifiedPeriodId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.QualifiedPeriodId, x.ReferrerUserId, x.QualifiedAt });
    }
}
