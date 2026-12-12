using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class PlatformWalletConfiguration : IEntityTypeConfiguration<PlatformWallet>
{
    public void Configure(EntityTypeBuilder<PlatformWallet> b)
    {
        b.ToTable("PlatformWallets"); b.HasKey(x => x.Id);
        b.Property(x => x.BankName).HasMaxLength(150); b.Property(x => x.AccountNumber).HasMaxLength(40);
        b.Property(x => x.AccountHolder).HasMaxLength(150); b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasData(new PlatformWallet { Revision = Guid.Parse("7c0ad693-ae80-4435-94bf-020a1830aa01"), UpdatedAt = DateTimeOffset.UnixEpoch });
    }
}
public sealed class PlatformWalletEntryConfiguration : IEntityTypeConfiguration<PlatformWalletEntry>
{
    public void Configure(EntityTypeBuilder<PlatformWalletEntry> b)
    {
        b.ToTable("PlatformWalletEntries"); b.HasKey(x => x.Id);
        b.HasIndex(x => x.ReversalOfEntryId).IsUnique().HasFilter("\"ReversalOfEntryId\" IS NOT NULL");
        b.HasOne<PlatformWalletEntry>().WithMany().HasForeignKey(x => x.ReversalOfEntryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.Reference).IsUnique(); b.HasIndex(x => x.CreatedAt);
        b.Property(x => x.Reference).HasMaxLength(180); b.Property(x => x.Type).HasMaxLength(40);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.CashDelta).HasPrecision(18, 2); b.Property(x => x.HeldDelta).HasPrecision(18, 2);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class PlatformWalletRequestConfiguration : IEntityTypeConfiguration<PlatformWalletRequest>
{
    public void Configure(EntityTypeBuilder<PlatformWalletRequest> b)
    {
        b.ToTable("PlatformWalletRequests", t => t.HasCheckConstraint("CK_PlatformWalletRequest_Amount", "\"Amount\" > 0 AND \"Amount\" = trunc(\"Amount\")")); b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasMaxLength(20); b.Property(x => x.Status).HasMaxLength(20);
        b.Property(x => x.Amount).HasPrecision(18, 2); b.Property(x => x.Note).HasMaxLength(1000);
        b.Property(x => x.BankName).HasMaxLength(150); b.Property(x => x.AccountNumber).HasMaxLength(40); b.Property(x => x.AccountHolder).HasMaxLength(150);
        b.Property(x => x.TransferReference).HasMaxLength(150);
        b.HasIndex(x => x.TransferReference).IsUnique().HasFilter("\"Status\" = 'CONFIRMED'");
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class PlatformVoucherBudgetConfiguration : IEntityTypeConfiguration<PlatformVoucherBudget>
{
    public void Configure(EntityTypeBuilder<PlatformVoucherBudget> b)
    {
        b.ToTable("PlatformVoucherBudgets", t => t.HasCheckConstraint("CK_PlatformVoucherBudget_Amount", "\"HeldAmount\" >= 0 AND \"InitialAmount\" > 0 AND \"Capacity\" > 0")); b.HasKey(x => x.Id);
        b.HasIndex(x => x.VoucherId).IsUnique();
        b.HasOne<Voucher>().WithMany().HasForeignKey(x => x.VoucherId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.InitialAmount).HasPrecision(18, 2); b.Property(x => x.UnitAmount).HasPrecision(18, 2); b.Property(x => x.HeldAmount).HasPrecision(18, 2);
    }
}
