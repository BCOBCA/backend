using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class MarketplaceTransferConfiguration:IEntityTypeConfiguration<MarketplaceTransfer>
{
    public void Configure(EntityTypeBuilder<MarketplaceTransfer> b)
    {
        b.ToTable("MarketplaceTransfers",t=>{
            t.HasCheckConstraint("CK_MarketplaceTransfer_Subject","\"SubjectType\" IN ('WITHDRAWAL','REFUND')");
            t.HasCheckConstraint("CK_MarketplaceTransfer_Amount","\"Amount\" > 0");
            t.HasCheckConstraint("CK_MarketplaceTransfer_ExpectedCash","\"ExpectedCashAmount\" >= 0 AND trunc(\"ExpectedCashAmount\") = \"ExpectedCashAmount\"");
            t.HasCheckConstraint("CK_MarketplaceTransfer_Status","\"Status\" IN ('PROCESSING','UNKNOWN','VERIFIED_FAILED','SUCCEEDED')");
            t.HasCheckConstraint("CK_MarketplaceTransfer_Proof","\"Status\" NOT IN ('VERIFIED_FAILED','SUCCEEDED') OR (\"CheckedAt\" IS NOT NULL AND \"CheckedByAccountId\" IS NOT NULL AND (\"ProofId\" IS NOT NULL OR (\"Status\" = 'SUCCEEDED' AND \"ActualCashAmount\" = 0)))");
            t.HasCheckConstraint("CK_MarketplaceTransfer_Success","\"Status\" <> 'SUCCEEDED' OR (\"BankReference\" <> '' AND \"ExecutedAt\" IS NOT NULL AND \"ActualCashAmount\" IS NOT NULL AND \"RoundingDifference\" IS NOT NULL AND \"ActualCashAmount\" = \"ExpectedCashAmount\" AND \"RoundingDifference\" = \"Amount\" - \"ActualCashAmount\" AND (\"ActualCashAmount\" = 0 OR \"BankAccountId\" IS NOT NULL))");
        });
        b.HasKey(x=>x.Id);FinanceColumns.Amounts(b);b.Property(x=>x.Version).IsRowVersion();
        b.Property(x=>x.SubjectType).HasMaxLength(30);b.Property(x=>x.Status).HasMaxLength(20);b.Property(x=>x.BankName).HasMaxLength(150);b.Property(x=>x.MaskedAccountNumber).HasMaxLength(12);
        b.Property(x=>x.BankReference).HasMaxLength(150);b.Property(x=>x.Reason).HasMaxLength(2000);b.Property(x=>x.RequestHash).HasMaxLength(64);b.Property(x=>x.OutcomeHash).HasMaxLength(64);
        b.HasIndex(x=>new{x.SubjectType,x.SubjectId}).IsUnique().HasFilter("\"Status\" IN ('PROCESSING','UNKNOWN','SUCCEEDED')");
        b.HasIndex(x=>x.BankReference).IsUnique().HasFilter("\"Status\" = 'SUCCEEDED' AND \"BankReference\" <> ''");
        b.HasOne<MarketplaceBankAccount>().WithMany().HasForeignKey(x=>x.BankAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.OwnerAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.PreparedByAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.CheckedByAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasForeignKey(x=>x.StoreId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MarketplaceFinancialProof>().WithMany().HasForeignKey(x=>x.ProofId).OnDelete(DeleteBehavior.Restrict);
    }
}
