using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;

namespace BCOBCA.BLL.Services;

// PayOS/MoMo are deliberately unavailable until a real, audited adapter is supplied.
// Configuration flags alone cannot turn this into a fake successful integration.
public sealed class UnavailableOnlineGateway(string provider):IOnlinePaymentGateway
{
    public string Provider { get; }=provider;
    public bool Available=>false;
    private static BusinessException Disabled()=>new("Thanh toán online chưa được kích hoạt. Vui lòng dùng phương thức đang hỗ trợ.",503);
    public Task<OnlineCheckoutResult> CreateOrGetAsync(OnlinePaymentIntent intent,CancellationToken ct)=>throw Disabled();
    public Task<VerifiedOnlinePayment?> VerifyAsync(string body,IReadOnlyDictionary<string,string> headers,CancellationToken ct)=>throw Disabled();
    public Task<OnlineRefundResult> RefundAsync(OnlineRefundIntent intent,CancellationToken ct)=>throw Disabled();
    public Task<OnlineRefundResult> QueryRefundAsync(OnlineRefundIntent intent,CancellationToken ct)=>throw Disabled();
}
