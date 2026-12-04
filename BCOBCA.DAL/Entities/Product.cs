namespace BCOBCA.DAL.Entities;

public sealed class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BrandId { get; set; }
    public Guid? StoreId { get; set; }
    public Guid CategoryId { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string SKU { get; set; } = "";
    public string Description { get; set; } = "";
    public string Specifications { get; set; } = "{}";
    public decimal BasePrice { get; set; }
    public int? ShippingWeightGrams { get; set; }
    public int? ShippingLengthCm { get; set; }
    public int? ShippingWidthCm { get; set; }
    public int? ShippingHeightCm { get; set; }
    public decimal? SalePrice { get; set; }
    public short ProductType { get; set; }
    public short Status { get; set; }
    public bool IsFeatured { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }
    public bool AffiliateEnabled { get; set; } = true;
    public decimal? AffiliateMaxRate { get; set; }
    public decimal? AffiliateBudget { get; set; }
    public bool AffiliateV2Enabled { get; set; }
    public decimal? AffiliateShopRate { get; set; }
    public bool AffiliateSuspended { get; set; }
    public string AffiliateSuspensionReason { get; set; } = "";
    public int AffiliateRevision { get; set; }
    public DateTimeOffset? AffiliateJoinedAt { get; set; }
}
