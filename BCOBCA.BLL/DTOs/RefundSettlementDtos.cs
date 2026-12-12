namespace BCOBCA.BLL.DTOs;

public sealed record RefundRequest(string Reason,string? Mode = null,ReturnLineInput[]? Items = null,string[]? Evidence = null,string ReasonCode="OTHER");
public sealed record CompleteWalletRefundRequest(string Reason);
public sealed record RefundStatusRequest(string Status, string ProviderRefundCode = "", bool RestockReturnedItems = false,string Reason = "",DateTimeOffset? ExecutedAt = null,decimal? ActualCashAmount = null);
public sealed record RefundDto(Guid Id, Guid OrderId, decimal Amount, string Reason, string Status, string ProviderRefundCode, bool RestockReturnedItems, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt,decimal ShippingDeductionAmount=0,decimal? CustomerRefundAmount=null,decimal ShippingRefundAmount=0,string Destination="ORIGINAL");
public sealed record SettlementDto(Guid Id, Guid OrderId, Guid BrandId, decimal GrossAmount, decimal FeeAmount, decimal NetAmount, decimal PaidAmount, string Status, string TransactionReference, DateTimeOffset CreatedAt, DateTimeOffset? PaidAt, Guid? StoreId = null, decimal ShopAffiliateAmount = 0, decimal RefundedShopAffiliateAmount = 0, decimal PlatformVoucherSubsidy = 0);
public sealed record SettlementPaymentRequest(string TransactionReference);
public sealed record SettlementAdjustmentDto(Guid Id, Guid SellerSettlementId, Guid RefundId, decimal Amount, decimal RemainingAmount, string Status, DateTimeOffset CreatedAt);
