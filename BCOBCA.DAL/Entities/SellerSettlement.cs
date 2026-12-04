namespace BCOBCA.DAL.Entities;

public sealed class SellerSettlement
{
    public decimal ShopAffiliateAmount { get; set; }
    public decimal RefundedShopAffiliateAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public string TransactionReference { get; set; } = "";
    public uint Version { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BrandId { get; set; }
    public Guid? StoreId { get; set; }
    public Guid SellerOrderId { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal FeeAmount { get; set; }
    public decimal NetAmount { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? SettledAt { get; set; }
    public decimal RefundedGross { get; set; }
    public decimal RefundedFee { get; set; }
    public decimal RefundedNet { get; set; }
    public decimal PlatformVoucherSubsidy { get; set; }
}
