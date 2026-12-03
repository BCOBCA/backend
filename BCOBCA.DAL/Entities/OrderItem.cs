namespace BCOBCA.DAL.Entities;

public sealed class OrderItem
{
    public decimal? AffiliateCommissionRateSnapshot { get; set; }
    public decimal? AffiliateCommissionAmountSnapshot { get; set; }
    public int? AffiliateRankSnapshot { get; set; }
    public string? AffiliateRankNameSnapshot { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? VariantId { get; set; }
    public Guid BrandId { get; set; }
    public Guid? StoreId { get; set; }
    public string ProductName { get; set; } = "";
    public string SKU { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal PlatformVoucherSubsidy { get; set; }
    public decimal TotalPrice { get; set; }
}
