using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class AfterSalesAttachmentConfiguration : IEntityTypeConfiguration<AfterSalesAttachment>
{
    public void Configure(EntityTypeBuilder<AfterSalesAttachment> b)
    {
        b.ToTable("AfterSalesAttachments", t => t.HasCheckConstraint("CK_AfterSalesAttachment_Size", "\"SizeBytes\" > 0 AND \"SizeBytes\" <= 26214400"));
        b.HasKey(x => x.Id); b.HasIndex(x => x.Url).IsUnique();
        b.Property(x => x.Url).HasMaxLength(2048); b.Property(x => x.MediaType).HasMaxLength(100); b.Property(x => x.FileName).HasMaxLength(255);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.UploaderAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ReturnShipmentConfiguration : IEntityTypeConfiguration<ReturnShipment>
{
    public void Configure(EntityTypeBuilder<ReturnShipment> b)
    {
        b.ToTable("ReturnShipments", t => t.HasCheckConstraint("CK_ReturnShipment_Attempt", "\"AttemptNumber\" > 0")); b.HasKey(x => x.Id);
        b.Property(x => x.AttemptNumber).HasDefaultValue(1);
        b.HasIndex(x => new { x.RefundId,x.AttemptNumber }).IsUnique();
        b.HasIndex(x => x.RefundId).IsUnique().HasDatabaseName("IX_ReturnShipments_ActiveRefund")
            .HasFilter("\"Status\" NOT IN ('DELIVERED', 'CANCELLED', 'FAILED')");
        b.HasIndex(x => x.ClientReference).IsUnique();
        b.HasIndex(x => x.TrackingCode).IsUnique().HasFilter("\"TrackingCode\" <> ''");
        b.HasIndex(x => new { x.Status, x.NextAttemptAt });
        b.Property(x => x.ClientReference).HasMaxLength(100); b.Property(x => x.Carrier).HasMaxLength(40);
        b.Property(x => x.TrackingCode).HasMaxLength(100); b.Property(x => x.Status).HasMaxLength(40); b.Property(x => x.FailureReason).HasMaxLength(2000);
        b.HasOne<Refund>().WithMany().HasForeignKey(x => x.RefundId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.RequestedByAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PlatformWalletReserveConfiguration : IEntityTypeConfiguration<PlatformWalletReserve>
{
    public void Configure(EntityTypeBuilder<PlatformWalletReserve> b)
    {
        b.ToTable("PlatformWalletReserves", t => t.HasCheckConstraint("CK_PlatformWalletReserve_Amount", "\"HeldAmount\" >= 0"));
        b.HasKey(x => x.Id); b.HasIndex(x => new { x.Kind, x.SourceId }).IsUnique();
        b.Property(x => x.Kind).HasMaxLength(40); b.Property(x => x.HeldAmount).HasPrecision(18, 2);
    }
}

public sealed class PlatformWalletCashReceiptConfiguration : IEntityTypeConfiguration<PlatformWalletCashReceipt>
{
    public void Configure(EntityTypeBuilder<PlatformWalletCashReceipt> b)
    {
        b.ToTable("PlatformWalletCashReceipts", t => t.HasCheckConstraint("CK_PlatformWalletCashReceipt_Amount", "\"Amount\" > 0 AND \"Amount\" = trunc(\"Amount\")"));
        b.HasKey(x => x.Id); b.HasIndex(x => x.BankReference).IsUnique(); b.HasIndex(x => new { x.Kind, x.SourceReference });
        b.Property(x => x.Kind).HasMaxLength(40); b.Property(x => x.SourceReference).HasMaxLength(180);
        b.Property(x => x.BankReference).HasMaxLength(150); b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
