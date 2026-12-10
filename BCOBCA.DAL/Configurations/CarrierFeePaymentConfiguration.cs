using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class CarrierFeePaymentConfiguration : IEntityTypeConfiguration<CarrierFeePayment>
{
    public void Configure(EntityTypeBuilder<CarrierFeePayment> b)
    {
        b.ToTable("CarrierFeePayments",t=>{
            t.HasCheckConstraint("CK_CarrierFeePayment_Amount","\"Amount\" > 0 AND \"From\" <= \"To\"");
            t.HasCheckConstraint("CK_CarrierFeePayment_Proof","octet_length(\"Content\") BETWEEN 12 AND 5242880");
        });
        b.HasKey(x=>x.Id);FinanceColumns.Amounts(b);
        b.Property(x=>x.IsPeriodPayment).HasDefaultValue(false);
        b.Property(x=>x.BankReference).HasMaxLength(150);b.HasIndex(x=>x.BankReference).IsUnique();b.HasIndex(x=>x.PaidAt);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
