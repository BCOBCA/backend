namespace BCOBCA.BLL.DTOs;

public sealed record PayOsOrderPayment(Guid Id,string OrderCode,decimal Amount,string PaymentStatus,string OrderStatus);
public sealed record PayOsCheckoutDto(Guid OrderId,Guid CheckoutGroupId,long OrderCode,decimal Amount,decimal AmountReceived,
    string Status,string CheckoutUrl,string QrCode,string BankBin,string AccountNumber,string AccountName,string Description,
    DateTimeOffset ExpiresAt,bool CanPay,PayOsOrderPayment[] Orders,decimal PendingRefundAmount=0,decimal RefundedUnallocatedAmount=0);
