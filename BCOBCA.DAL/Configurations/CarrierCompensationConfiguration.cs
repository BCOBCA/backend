using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class CarrierCompensationConfiguration : IEntityTypeConfiguration<CarrierCompensation>
{
    public void Configure(EntityTypeBuilder<CarrierCompensation> b)
    {
        b.ToTable("CarrierCompensations",t=>t.HasCheckConstraint("CK_CarrierCompensation_Amounts","\"ClaimedAmount\" > 0 AND (\"ApprovedAmount\" IS NULL OR (\"ApprovedAmount\" >= 0 AND \"ApprovedAmount\" <= \"ClaimedAmount\"))"));
        b.HasKey(x=>x.Id);FinanceColumns.Amounts(b);b.Property(x=>x.Version).IsRowVersion();
        b.ToTable(t=>t.HasCheckConstraint("CK_CarrierCompensation_Cash","(\"ReceivedCashAmount\" IS NULL AND \"RoundingDifference\" IS NULL) OR (\"ReceivedCashAmount\" >= 0 AND trunc(\"ReceivedCashAmount\") = \"ReceivedCashAmount\" AND \"ReceivedCashAmount\" - \"ApprovedAmount\" = \"RoundingDifference\")"));
        b.Property(x=>x.Reference).HasMaxLength(150);b.Property(x=>x.BankReference).HasMaxLength(150);
        b.HasIndex(x=>x.Reference).IsUnique();b.HasIndex(x=>x.BankReference).IsUnique().HasFilter("\"BankReference\" <> ''");
        b.HasOne<Shipment>().WithMany().HasForeignKey(x=>x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
