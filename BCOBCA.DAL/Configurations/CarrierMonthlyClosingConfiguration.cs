using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class CarrierMonthlyClosingConfiguration : IEntityTypeConfiguration<CarrierMonthlyClosing>
{
    public void Configure(EntityTypeBuilder<CarrierMonthlyClosing> b)
    {
        b.ToTable("CarrierMonthlyClosings",t=>t.HasCheckConstraint("CK_CarrierMonthlyClosing_Month","EXTRACT(DAY FROM \"Month\") = 1"));
        b.HasKey(c=>c.Month);FinanceColumns.Amounts(b);
        b.HasOne<Account>().WithMany().HasForeignKey(c=>c.ClosedByAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
