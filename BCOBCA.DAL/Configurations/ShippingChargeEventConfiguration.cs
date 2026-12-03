using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class ShippingChargeEventConfiguration : IEntityTypeConfiguration<ShippingChargeEvent>
{
    public void Configure(EntityTypeBuilder<ShippingChargeEvent> b)
    {
        b.ToTable("ShippingChargeEvents",t=>t.HasCheckConstraint("CK_ShippingChargeEvent_Conservation",
            "\"Amount\" = \"PlatformCost\" + \"ShopLiability\" + \"CustomerLiability\" + \"UnassignedLiability\" + \"CarrierLiability\""));
        b.HasKey(e=>e.Id);FinanceColumns.Amounts(b);
        b.Property(e=>e.Kind).HasMaxLength(30);b.Property(e=>e.Reference).HasMaxLength(150);
        b.Property(e=>e.Cause).HasMaxLength(40);b.Property(e=>e.CaseType).HasMaxLength(30);
        b.Property(e=>e.EvidenceReference).HasMaxLength(150);
        b.HasIndex(e=>e.Reference).IsUnique();
        b.HasIndex(e=>e.PreviousEventId).IsUnique();
        b.HasIndex(e=>e.ShippingChargeId).IsUnique().HasFilter("\"Kind\" = 'BASELINE'");
        b.HasIndex(e=>new{e.ShippingChargeId,e.OccurredAt});
        b.HasOne<ShippingCharge>().WithMany().HasForeignKey(e=>e.ShippingChargeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ShippingChargeEvent>().WithMany().HasForeignKey(e=>e.PreviousEventId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(e=>e.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ClosedFinancePeriodConfiguration : IEntityTypeConfiguration<ClosedFinancePeriod>
{
    public void Configure(EntityTypeBuilder<ClosedFinancePeriod> b)
    {
        b.ToTable("ClosedFinancePeriods",t=>t.HasCheckConstraint("CK_ClosedFinancePeriod_FirstDay","EXTRACT(DAY FROM \"Month\") = 1"));
        b.HasKey(p=>p.Month);b.Property(p=>p.Reference).HasMaxLength(150);b.Property(p=>p.Reason).HasMaxLength(2000);
        b.HasIndex(p=>p.Reference).IsUnique();
        b.HasOne<Account>().WithMany().HasForeignKey(p=>p.ClosedByAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
