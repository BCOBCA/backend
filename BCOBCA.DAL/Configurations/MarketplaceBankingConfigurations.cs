using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class MarketplaceBankAccountConfiguration : IEntityTypeConfiguration<MarketplaceBankAccount>
{
    public void Configure(EntityTypeBuilder<MarketplaceBankAccount> b)
    {
        b.ToTable("MarketplaceBankAccounts",t=>{
            t.HasCheckConstraint("CK_MarketplaceBankAccount_Status","\"Status\" IN ('PENDING','VERIFIED','REJECTED','REVOKED')");
            t.HasCheckConstraint("CK_MarketplaceBankAccount_Purpose","(\"Purpose\" = 'SHOP_WITHDRAWAL' AND \"StoreId\" IS NOT NULL) OR (\"Purpose\" = 'CUSTOMER_REFUND' AND \"StoreId\" IS NULL)");
            t.HasCheckConstraint("CK_MarketplaceBankAccount_Verified","\"Status\" <> 'VERIFIED' OR (\"VerifiedAt\" IS NOT NULL AND \"VerifiedByAccountId\" IS NOT NULL AND \"VerificationProofId\" IS NOT NULL)");
        });
        b.HasKey(x=>x.Id);b.Property(x=>x.Version).IsRowVersion();
        b.Property(x=>x.Purpose).HasMaxLength(30);b.Property(x=>x.Status).HasMaxLength(20);
        b.Property(x=>x.BankName).HasMaxLength(150);b.Property(x=>x.MaskedAccountNumber).HasMaxLength(12);
        b.Property(x=>x.RequestHash).HasMaxLength(64);b.Property(x=>x.ReviewHash).HasMaxLength(64);b.Property(x=>x.ReviewReason).HasMaxLength(2000);
        b.HasIndex(x=>new{x.OwnerAccountId,x.Status,x.Purpose});
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.OwnerAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.VerifiedByAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasForeignKey(x=>x.StoreId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MarketplaceFinancialProof>().WithMany().HasForeignKey(x=>x.VerificationProofId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class MarketplaceFinancialProofConfiguration : IEntityTypeConfiguration<MarketplaceFinancialProof>
{
    public void Configure(EntityTypeBuilder<MarketplaceFinancialProof> b)
    {
        b.ToTable("MarketplaceFinancialProofs",t=>{
            t.HasCheckConstraint("CK_MarketplaceFinancialProof_Size","octet_length(\"Content\") BETWEEN 12 AND 5242880");
            t.HasCheckConstraint("CK_MarketplaceFinancialProof_Type","\"ContentType\" IN ('image/png','image/jpeg','image/webp')");
        });
        b.HasKey(x=>x.Id);b.Property(x=>x.SubjectType).HasMaxLength(40);b.Property(x=>x.FileName).HasMaxLength(150);b.Property(x=>x.ContentType).HasMaxLength(40);b.Property(x=>x.Sha256).HasMaxLength(64);
        b.HasIndex(x=>new{x.SubjectType,x.SubjectId});
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.OwnerAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.UploadedByAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
