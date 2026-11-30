using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Interfaces;

public interface IOnlinePaymentGateway
{
    string Provider { get; }
    bool Available { get; }
    // MerchantReference is stable per payment. An adapter must resolve an existing
    // intent after timeout/retry instead of creating a second customer charge.
    Task<OnlineCheckoutResult> CreateOrGetAsync(OnlinePaymentIntent intent,CancellationToken ct);
    // Return only authenticated, provider-verified facts bound to this merchant.
    // Browser redirects and unsigned client payloads must never produce this value.
    Task<VerifiedOnlinePayment?> VerifyAsync(string body,IReadOnlyDictionary<string,string> headers,CancellationToken ct);
    // RefundId is the provider idempotency key. UNKNOWN is never a successful refund.
    Task<OnlineRefundResult> RefundAsync(OnlineRefundIntent intent,CancellationToken ct);
    // Query the immutable original refund after a timeout/restart. This method must
    // never send a new transfer. A missing/unverifiable outcome remains UNKNOWN.
    Task<OnlineRefundResult> QueryRefundAsync(OnlineRefundIntent intent,CancellationToken ct);
}
