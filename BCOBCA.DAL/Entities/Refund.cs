namespace BCOBCA.DAL.Entities;

public sealed class Refund
{
    public string ReasonCode { get; set; } = "OTHER";
    public string Destination { get; set; } = "ORIGINAL";
    public decimal? ActualCashAmount { get; set; }
    public decimal? RoundingDifference { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public bool RestockReturnedItems { get; set; }
    public uint Version { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PaymentId { get; set; }
    public decimal Amount { get; set; }
    public decimal ShippingDeductionAmount { get; set; }
    public decimal ShippingRefundAmount { get; set; }
    public string Reason { get; set; } = "";
    public string Status { get; set; } = "";
    public string ProviderRefundCode { get; set; } = "";
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Mode { get; set; } = "LEGACY_FULL";
    public string ReturnStage { get; set; } = "LEGACY";
    public string EvidenceJson { get; set; } = "[]";
    public string ShopResponse { get; set; } = "";
    public DateTimeOffset? ShopResponseDueAt { get; set; }
    public DateTimeOffset? StageDueAt { get; set; }
    public Guid? OnlineBankReceiptId { get; set; }
    public string ReturnCarrier { get; set; } = "";
    public string ReturnTrackingCode { get; set; } = "";
    public DateTimeOffset? ReturnReceivedAt { get; set; }
    public decimal FeeReversal { get; set; }
    public decimal SellerNetReversal { get; set; }
    public long ReversedPoints { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
}
