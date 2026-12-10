using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class CarrierCodCollectionConfiguration : IEntityTypeConfiguration<CarrierCodCollection>
{
    public void Configure(EntityTypeBuilder<CarrierCodCollection> b)
    {
        b.ToTable("CarrierCodCollections",t=>t.HasCheckConstraint("CK_CarrierCodCollection","\"Amount\" > 0"));b.HasKey(x=>x.Id);FinanceColumns.Amounts(b);
        b.HasIndex(x=>new{x.ShipmentId,x.CollectedAt});b.HasOne<Shipment>().WithMany().HasForeignKey(x=>x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CarrierCodTransferConfiguration : IEntityTypeConfiguration<CarrierCodTransfer>
{
    public void Configure(EntityTypeBuilder<CarrierCodTransfer> b)
    {
        b.ToTable("CarrierCodTransfers",t => t.HasCheckConstraint("CK_CarrierCodTransfer","\"Amount\" > 0 AND \"From\" <= \"To\" AND \"Status\" IN ('PENDING','CONFIRMED','CANCELLED')"));
        b.HasKey(x=>x.Id);FinanceColumns.Amounts(b);b.Property(x=>x.Code).HasMaxLength(25);b.HasIndex(x=>x.Code).IsUnique();
        b.Property(x=>x.IsPeriodReceipt).HasDefaultValue(false);
        b.Property(x=>x.Revision).IsConcurrencyToken();b.Property(x=>x.BankReference).HasMaxLength(150);
        b.HasIndex(x=>x.BankReference).IsUnique().HasFilter("\"BankReference\" <> ''");b.HasIndex(x=>x.CreatedAt);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class CarrierCodLineConfiguration : IEntityTypeConfiguration<CarrierCodLine>
{
    public void Configure(EntityTypeBuilder<CarrierCodLine> b)
    {
        b.ToTable("CarrierCodLines",t=>t.HasCheckConstraint("CK_CarrierCodLine","\"Amount\" > 0"));b.HasKey(x=>x.Id);FinanceColumns.Amounts(b);
        b.HasIndex(x=>new{x.TransferId,x.ShipmentId}).IsUnique();b.HasIndex(x=>x.ShipmentId);
        b.HasOne<CarrierCodTransfer>().WithMany().HasForeignKey(x=>x.TransferId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Shipment>().WithMany().HasForeignKey(x=>x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class CarrierCodEvidenceConfiguration : IEntityTypeConfiguration<CarrierCodEvidence>
{
    public void Configure(EntityTypeBuilder<CarrierCodEvidence> b)
    {
        b.ToTable("CarrierCodEvidence",t=>t.HasCheckConstraint("CK_CarrierCodEvidence_Size","octet_length(\"Content\") BETWEEN 1 AND 5242880"));b.HasKey(x=>x.Id);
        b.HasIndex(x=>new{x.TransferId,x.Sha256}).IsUnique();
        b.HasOne<CarrierCodTransfer>().WithMany().HasForeignKey(x=>x.TransferId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.UploadedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class CarrierCodEventConfiguration : IEntityTypeConfiguration<CarrierCodEvent>
{
    public void Configure(EntityTypeBuilder<CarrierCodEvent> b)
    {
        b.ToTable("CarrierCodEvents");b.HasKey(x=>x.Id);b.HasIndex(x=>new{x.TransferId,x.CreatedAt});
        b.HasOne<CarrierCodTransfer>().WithMany().HasForeignKey(x=>x.TransferId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x=>x.ActorAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CarrierCodEvidence>().WithMany().HasForeignKey(x=>x.EvidenceId).OnDelete(DeleteBehavior.Restrict);
    }
}
