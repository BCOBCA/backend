namespace BCOBCA.BLL.DTOs;

public sealed record OnlinePaymentCapability(string Provider,bool Available,string Reason);
public sealed record OnlinePaymentIntent(Guid PaymentId,string MerchantReference,decimal Amount,string Currency);
public sealed record OnlineCheckoutResult(Guid PaymentId,string Provider,string ProviderReference,string CheckoutUrl);
public sealed record VerifiedOnlinePayment(Guid PaymentId,string ProviderReference,string EventId,string TransactionCode,decimal Amount,string Currency,string Status,DateTimeOffset OccurredAt);
public sealed record OnlineNotificationResult(Guid PaymentId,string Status,bool Changed,bool RequiresReview=false);
public sealed record OnlineRefundIntent(Guid RefundId,Guid PaymentId,string ProviderReference,decimal Amount,string Currency);
public sealed record OnlineRefundResult(string Status,string TransactionCode,DateTimeOffset OccurredAt,decimal? CashAmount=null);
