using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.ToTable("OrderItems");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AffiliatePolicyVersion).HasMaxLength(40).HasDefaultValue("LEGACY");
        builder.Property(x => x.AffiliateBaseSnapshot).HasPrecision(18,2);
        builder.Property(x => x.AffiliateShopAmountSnapshot).HasPrecision(18,2);
        builder.Property(x => x.AffiliatePlatformAmountSnapshot).HasPrecision(18,2);
        builder.Property(x => x.AffiliateShopRateSnapshot).HasPrecision(7,4);
        builder.Property(x => x.AffiliatePlatformRateSnapshot).HasPrecision(7,4);
        builder.ToTable(t => t.HasCheckConstraint("CK_OrderItems_AffiliateV2Funding",
            "\"AffiliatePolicyVersion\" <> 'PRODUCT_AFFILIATE_V2' OR (\"AffiliateBaseSnapshot\" >= 0 AND \"AffiliateShopRateSnapshot\" BETWEEN 0 AND 0.15 AND \"AffiliatePlatformRateSnapshot\" BETWEEN 0 AND 0.10 AND \"AffiliateShopAmountSnapshot\" >= 0 AND \"AffiliatePlatformAmountSnapshot\" >= 0 AND \"AffiliateCommissionAmountSnapshot\" = \"AffiliateShopAmountSnapshot\" + \"AffiliatePlatformAmountSnapshot\" AND \"AffiliateCommissionRateSnapshot\" = \"AffiliateShopRateSnapshot\" + \"AffiliatePlatformRateSnapshot\")"));
        builder.HasOne<AffiliateProfile>().WithMany().HasForeignKey(x => x.AffiliateProfileIdSnapshot).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AffiliateLink>().WithMany().HasForeignKey(x => x.AffiliateLinkIdSnapshot).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AffiliateVisit>().WithMany().HasForeignKey(x => x.AffiliateVisitIdSnapshot).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AffiliateSponsorship>().WithMany().HasForeignKey(x => x.AffiliateSponsorshipIdSnapshot).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.PlatformVoucherSubsidy).HasPrecision(18,2);
        builder.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.OrderId).HasColumnType("uuid").IsRequired();
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.ProductId).HasColumnType("uuid").IsRequired();
        builder.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.VariantId).HasColumnType("uuid");
        builder.HasOne<ProductVariant>().WithMany().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.BrandId).HasColumnType("uuid").IsRequired();
        builder.HasOne<Brand>().WithMany().HasForeignKey(x => x.BrandId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.ProductName).HasColumnType("varchar(250)").IsRequired();
        builder.Property(x => x.SKU).HasColumnType("varchar(100)").IsRequired();
        builder.Property(x => x.Quantity).HasColumnType("int").IsRequired();
        builder.Property(x => x.UnitPrice).HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(x => x.DiscountAmount).HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(x => x.TotalPrice).HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(x=>x.AffiliateCommissionRateSnapshot).HasPrecision(7,4);
        builder.Property(x=>x.AffiliateCommissionAmountSnapshot).HasPrecision(18,2);
        builder.Property(x=>x.AffiliateRankNameSnapshot).HasMaxLength(100);
        builder.ToTable(t=>t.HasCheckConstraint("CK_OrderItems_AffiliateSnapshot",
            "(\"AffiliateCommissionRateSnapshot\" IS NULL AND \"AffiliateCommissionAmountSnapshot\" IS NULL) OR (\"AffiliateCommissionRateSnapshot\" IS NOT NULL AND \"AffiliateCommissionAmountSnapshot\" IS NOT NULL AND \"AffiliateCommissionRateSnapshot\" BETWEEN 0 AND 1 AND \"AffiliateCommissionAmountSnapshot\" >= 0)"));
        builder.ToTable(t => t.HasCheckConstraint("CK_OrderItems_Valid", "\"Quantity\" > 0 AND \"UnitPrice\" >= 0 AND \"TotalPrice\" >= 0"));
    }
}
