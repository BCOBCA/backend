using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

internal static class FinanceColumns
{
    public static void Amounts<T>(EntityTypeBuilder<T> b) where T : class
    {
        foreach (var p in b.Metadata.GetProperties().Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        { p.SetPrecision(18);p.SetScale(2); }
    }
}
public sealed class MarketplaceFinanceConfigurationMapping : IEntityTypeConfiguration<MarketplaceFinanceConfiguration>
{
    public void Configure(EntityTypeBuilder<MarketplaceFinanceConfiguration> b)
    {
        b.ToTable("MarketplaceFinanceConfigurations",t => t.HasCheckConstraint("CK_MarketplaceFinanceConfiguration","\"ShopResponseHours\" BETWEEN 1 AND 168 AND \"MinimumWithdrawal\" > 0 AND \"MaximumWithdrawal\" >= \"MinimumWithdrawal\""));
        b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.Property(x => x.Revision).IsConcurrencyToken();
        b.Property(x => x.SponsorStandardShipping).HasDefaultValue(false);
        b.HasData(new MarketplaceFinanceConfiguration { Revision = Guid.Parse("9cb9bd15-e718-4496-97a4-e1c6e8a003ba") });
    }
}
public sealed class PlatformReceiptConfiguration : IEntityTypeConfiguration<PlatformReceipt>
{
    public void Configure(EntityTypeBuilder<PlatformReceipt> b)
    {
        b.ToTable("PlatformReceipts",t => t.HasCheckConstraint("CK_PlatformReceipt_Amounts","\"Amount\" > 0 AND \"CashAmount\" >= 0 AND \"OffsetAmount\" >= 0 AND \"Amount\" = \"CashAmount\" + \"OffsetAmount\""));
        b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.Property(x => x.Reference).HasMaxLength(180);b.Property(x => x.Source).HasMaxLength(20);
        b.HasIndex(x => x.Reference).IsUnique();b.HasIndex(x => new { x.PaymentId,x.ReceivedAt });
        b.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CarrierReconciliation>().WithMany().HasForeignKey(x => x.ReconciliationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OnlineBankReceipt>().WithMany().HasForeignKey(x => x.OnlineBankReceiptId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.OnlineBankReceiptId,x.PaymentId }).IsUnique().HasFilter("\"OnlineBankReceiptId\" IS NOT NULL");
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class CarrierReconciliationConfiguration : IEntityTypeConfiguration<CarrierReconciliation>
{
    public void Configure(EntityTypeBuilder<CarrierReconciliation> b)
    {
        b.ToTable("CarrierReconciliations",t => t.HasCheckConstraint("CK_CarrierReconciliation_Amounts","\"CodAmount\" >= 0 AND \"FeeOffset\" >= 0 AND \"CashReceived\" >= 0 AND \"FeeOffset\" <= \"CodAmount\""));
        b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.Property(x => x.Reference).HasMaxLength(150);b.Property(x => x.BankReference).HasMaxLength(150);
        b.HasIndex(x => x.Reference).IsUnique();b.HasIndex(x => x.BankReference).IsUnique().HasFilter("\"BankReference\" <> '' AND \"Status\" = 'CONFIRMED'");
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class ShippingChargeConfiguration : IEntityTypeConfiguration<ShippingCharge>
{
    public void Configure(EntityTypeBuilder<ShippingCharge> b)
    {
        b.ToTable("ShippingCharges",t => t.HasCheckConstraint("CK_ShippingCharge_Amounts","\"EstimatedAmount\" >= 0 AND (\"ActualAmount\" IS NULL OR \"ActualAmount\" >= 0) AND \"OffsetAmount\" >= 0 AND \"CashPaidAmount\" >= 0"));
        b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.Property(x => x.Reference).HasMaxLength(150);b.HasIndex(x => x.Reference).IsUnique();b.Property(x => x.Version).IsRowVersion();
        b.HasOne<Shipment>().WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class ShopLedgerEntryConfiguration : IEntityTypeConfiguration<ShopLedgerEntry>
{
    public void Configure(EntityTypeBuilder<ShopLedgerEntry> b)
    {
        b.ToTable("ShopLedgerEntries");b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.Property(x => x.Reference).HasMaxLength(180);b.Property(x => x.Type).HasMaxLength(40);
        b.HasIndex(x => x.Reference).IsUnique();b.HasIndex(x => new { x.StoreId,x.CreatedAt });
        b.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class ShopWithdrawalConfiguration : IEntityTypeConfiguration<ShopWithdrawal>
{
    public void Configure(EntityTypeBuilder<ShopWithdrawal> b)
    {
        b.ToTable("ShopWithdrawals",t => t.HasCheckConstraint("CK_ShopWithdrawal_Amounts","\"Amount\" > 0"));b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.Property(x => x.Version).IsRowVersion();
        b.ToTable(t=>t.HasCheckConstraint("CK_ShopWithdrawal_Cash","(\"ActualCashAmount\" IS NULL AND \"RoundingDifference\" IS NULL) OR (\"ActualCashAmount\" IS NOT NULL AND \"RoundingDifference\" IS NOT NULL AND \"ActualCashAmount\" >= 0 AND trunc(\"ActualCashAmount\") = \"ActualCashAmount\" AND \"RoundingDifference\" = \"Amount\" - \"ActualCashAmount\")"));
        b.Property(x => x.IdempotencyKey).HasMaxLength(100);b.Property(x => x.RequestHash).HasMaxLength(64);b.Property(x => x.TransferReference).HasMaxLength(150);
        b.HasIndex(x => new { x.StoreId,x.IdempotencyKey }).IsUnique();b.HasIndex(x => x.TransferReference).IsUnique().HasFilter("\"TransferReference\" <> ''");
        b.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class OrderComplaintConfiguration : IEntityTypeConfiguration<OrderComplaint>
{
    public void Configure(EntityTypeBuilder<OrderComplaint> b)
    {
        b.ToTable("OrderComplaints");b.HasKey(x => x.Id);b.Property(x => x.Version).IsRowVersion();b.HasIndex(x => new { x.OrderId,x.Status });
        b.Property(x => x.InitiatorSide).HasMaxLength(10).HasDefaultValue("BUYER");
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.InitiatorAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Refund>().WithMany().HasForeignKey(x => x.RefundId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class RefundLineConfiguration : IEntityTypeConfiguration<RefundLine>
{
    public void Configure(EntityTypeBuilder<RefundLine> b)
    {
        b.ToTable("RefundLines",t => t.HasCheckConstraint("CK_RefundLine_Amounts","\"Quantity\" > 0 AND \"Amount\" >= 0"));b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.HasIndex(x => new { x.RefundId,x.OrderItemId }).IsUnique();
        b.HasOne<Refund>().WithMany().HasForeignKey(x => x.RefundId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OrderItem>().WithMany().HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class AfterSalesEventConfiguration : IEntityTypeConfiguration<AfterSalesEvent>
{
    public void Configure(EntityTypeBuilder<AfterSalesEvent> b)
    {
        b.ToTable("AfterSalesEvents");b.HasKey(x => x.Id);b.HasIndex(x => new { x.OrderId,x.CreatedAt });
        b.Property(x => x.EvidenceJson).HasDefaultValue("[]");
        b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Refund>().WithMany().HasForeignKey(x => x.RefundId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OrderComplaint>().WithMany().HasForeignKey(x => x.ComplaintId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class SettlementRefundAllocationConfiguration : IEntityTypeConfiguration<SettlementRefundAllocation>
{
    public void Configure(EntityTypeBuilder<SettlementRefundAllocation> b)
    {
        b.ToTable("SettlementRefundAllocations",t => t.HasCheckConstraint("CK_SettlementRefundAllocation_Amounts","\"GrossAmount\" >= 0 AND \"FeeAmount\" >= 0 AND \"NetAmount\" >= 0 AND \"ShopAffiliateAmount\" >= 0 AND \"GrossAmount\" = \"FeeAmount\" + \"NetAmount\" + \"ShopAffiliateAmount\""));
        b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.HasIndex(x => new { x.RefundId,x.SettlementId }).IsUnique();
        b.Property(x => x.ShopAffiliateAmount).HasPrecision(18,2).HasDefaultValue(0m);
        b.HasOne<Refund>().WithMany().HasForeignKey(x => x.RefundId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SellerSettlement>().WithMany().HasForeignKey(x => x.SettlementId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class CarrierChargeAllocationConfiguration : IEntityTypeConfiguration<CarrierChargeAllocation>
{
    public void Configure(EntityTypeBuilder<CarrierChargeAllocation> b)
    {
        b.ToTable("CarrierChargeAllocations");b.HasKey(x => x.Id);FinanceColumns.Amounts(b);b.HasIndex(x => new { x.ReconciliationId,x.ShippingChargeId }).IsUnique();
        b.HasOne<CarrierReconciliation>().WithMany().HasForeignKey(x => x.ReconciliationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ShippingCharge>().WithMany().HasForeignKey(x => x.ShippingChargeId).OnDelete(DeleteBehavior.Restrict);
    }
}
