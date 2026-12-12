namespace BCOBCA.DAL.Entities;

public sealed class MarketplaceFinanceConfiguration
{
    public static readonly Guid SingletonId = Guid.Parse("d3116674-d1e5-4497-9ae0-e788203c4621");
    public Guid Id { get; set; } = SingletonId;
    public int ShopResponseHours { get; set; } = 24;
    // Legacy compatibility field; checkout support is determined exclusively by applied vouchers.
    public bool SponsorStandardShipping { get; set; }
    public decimal MinimumWithdrawal { get; set; } = 50000;
    public decimal MaximumWithdrawal { get; set; } = 50000000;
    public Guid Revision { get; set; } = Guid.NewGuid();
    public string CodBankBin { get; set; } = "";
    public string CodBankName { get; set; } = "";
    public string CodAccountNumber { get; set; } = "";
    public string CodAccountHolder { get; set; } = "";
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class PlatformReceipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PaymentId { get; set; }
    public Guid? ReconciliationId { get; set; }
    public Guid? OnlineBankReceiptId { get; set; }
    public string Source { get; set; } = "";
    public string Reference { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal CashAmount { get; set; }
    public decimal OffsetAmount { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ActorAccountId { get; set; }
}

public sealed class CarrierReconciliation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Reference { get; set; } = "";
    public string BankReference { get; set; } = "";
    public string Carrier { get; set; } = "GHN";
    public string Status { get; set; } = "CONFIRMED";
    public string Note { get; set; } = "";
    public string DetailsJson { get; set; } = "{}";
    public decimal CodAmount { get; set; }
    public decimal FeeOffset { get; set; }
    public decimal CashReceived { get; set; }
    public decimal Difference { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid ActorAccountId { get; set; }
}

public sealed class ShippingCharge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ShipmentId { get; set; }
    public Guid? StoreId { get; set; }
    public string Kind { get; set; } = "OUTBOUND";
    public string Payer { get; set; } = "PLATFORM";
    public string Reference { get; set; } = "";
    public string Reason { get; set; } = "";
    public decimal EstimatedAmount { get; set; }
    public decimal? ActualAmount { get; set; }
    public DateTimeOffset? ActualConfirmedAt { get; set; }
    public decimal OffsetAmount { get; set; }
    public decimal CashPaidAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ActorAccountId { get; set; }
    public uint Version { get; set; }
}

// Immutable postings: positive credit/release, negative fee/refund/withdrawal hold.
// WITHDRAW_PAID is a zero-balance posting; the original hold already removed spending power.
public sealed class ShopLedgerEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoreId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? SourceId { get; set; }
    public string Type { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Reason { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal CashAmount { get; set; }
    public decimal OffsetAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ActorAccountId { get; set; }
}

public sealed class ShopWithdrawal
{
    public decimal? ActualCashAmount { get; set; }
    public decimal? RoundingDifference { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoreId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public decimal Amount { get; set; }
    public string BankName { get; set; } = "";
    public string MaskedAccountNumber { get; set; } = "";
    public string DetailsEncrypted { get; set; } = "";
    public string Status { get; set; } = "PENDING";
    public string TransferReference { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class OrderComplaint
{
    public Guid? InitiatorAccountId { get; set; }
    public string InitiatorSide { get; set; } = "BUYER";
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid? RefundId { get; set; }
    public Guid UserId { get; set; }
    public string Subject { get; set; } = "";
    public string EvidenceJson { get; set; } = "[]";
    public string Status { get; set; } = "OPEN";
    public string Resolution { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class RefundLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RefundId { get; set; }
    public Guid OrderItemId { get; set; }
    public int Quantity { get; set; }
    public decimal Amount { get; set; }
    public decimal PlatformVoucherSubsidy { get; set; }
}

public sealed class AfterSalesEvent
{
    public string EvidenceJson { get; set; } = "[]";
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid? RefundId { get; set; }
    public Guid? ComplaintId { get; set; }
    public Guid? ActorAccountId { get; set; }
    public string Action { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SettlementRefundAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RefundId { get; set; }
    public Guid SettlementId { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal FeeAmount { get; set; }
    public decimal NetAmount { get; set; }
    public decimal ShopAffiliateAmount { get; set; }
    public decimal PlatformVoucherSubsidy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class CarrierChargeAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReconciliationId { get; set; }
    public Guid ShippingChargeId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}
