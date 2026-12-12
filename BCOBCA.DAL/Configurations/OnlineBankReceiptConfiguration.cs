using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class OnlineBankReceiptConfiguration:IEntityTypeConfiguration<OnlineBankReceipt>
{
    public void Configure(EntityTypeBuilder<OnlineBankReceipt> b)
    {
        b.ToTable("OnlineBankReceipts",t=>t.HasCheckConstraint("CK_OnlineBankReceipt_Amount","\"Amount\" > 0"));b.HasKey(x=>x.Id);
        b.Property(x=>x.Provider).HasMaxLength(30);b.Property(x=>x.BankReference).HasMaxLength(150);b.Property(x=>x.Amount).HasPrecision(18,2);b.Property(x=>x.EvidenceJson).HasColumnType("jsonb");
        b.HasIndex(x=>new{x.Provider,x.BankReference}).IsUnique();b.HasIndex(x=>x.CheckoutGroupId);b.HasIndex(x=>x.PostedAt);
        b.HasOne<Payment>().WithMany().HasForeignKey(x=>x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x=>x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
