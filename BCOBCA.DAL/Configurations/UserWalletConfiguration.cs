using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class UserWalletConfiguration : IEntityTypeConfiguration<UserWallet>
{
    public void Configure(EntityTypeBuilder<UserWallet> builder)
    {
        builder.ToTable("UserWallets", t => t.HasCheckConstraint("CK_UserWallets_Balance", "\"AvailableBalance\" >= 0 AND \"Currency\" = 'VND'"));
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.UserId).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.AvailableBalance).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasColumnType("char(3)").IsRequired();
        builder.Property(x => x.Version).IsRowVersion();
    }
}
public sealed class UserWalletTransactionConfiguration : IEntityTypeConfiguration<UserWalletTransaction>
{
    public void Configure(EntityTypeBuilder<UserWalletTransaction> builder)
    {
        builder.ToTable("UserWalletTransactions", t => t.HasCheckConstraint("CK_UserWalletTransactions_Amount", "\"Amount\" <> 0 AND \"BalanceAfter\" >= 0"));
        builder.HasKey(x => x.Id);
        builder.HasOne<UserWallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.WalletId, x.Type, x.ReferenceType, x.ReferenceId }).IsUnique();
        builder.HasIndex(x => new { x.WalletId, x.CreatedAt });
        builder.HasIndex(x => new { x.ReferenceType, x.ReferenceId, x.Type });
        builder.Property(x => x.Amount).HasPrecision(18, 2); builder.Property(x => x.BalanceAfter).HasPrecision(18, 2);
        builder.Property(x => x.Type).HasMaxLength(40).IsRequired(); builder.Property(x => x.ReferenceType).HasMaxLength(40).IsRequired();
    }
}
public sealed class AffiliateWalletTransferConfiguration : IEntityTypeConfiguration<AffiliateWalletTransfer>
{
    public void Configure(EntityTypeBuilder<AffiliateWalletTransfer> builder)
    {
        builder.ToTable("AffiliateWalletTransfers", t => t.HasCheckConstraint("CK_AffiliateWalletTransfers_Amount", "\"Amount\" > 0"));
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AffiliateWallet>().WithMany().HasForeignKey(x => x.SourceWalletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserWallet>().WithMany().HasForeignKey(x => x.DestinationWalletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.UserId, x.IdempotencyKey }).IsUnique();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired(); builder.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
    }
}
