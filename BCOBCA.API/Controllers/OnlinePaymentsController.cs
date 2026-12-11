using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BCOBCA.API.Controllers;

[ApiController,Route("api/payments/online"),ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class OnlinePaymentsController(OnlinePaymentService payments,IAuthService auth,PayOsCheckoutService payos):ControllerBase
{
    [AllowAnonymous,HttpGet("capabilities")]
    public IActionResult Capabilities()=>Ok(ApiResponse<OnlinePaymentCapability[]>.Ok(payments.Capabilities()
        .Where(c=>c.Provider!="PAYOS").Append(new("PAYOS",payos.Available,payos.Available?"Sẵn sàng":"Chưa kích hoạt thanh toán QR PayOS")).ToArray()));
    [Authorize,HttpPost("{provider}/{paymentId:guid}/checkout")]
    public async Task<IActionResult> Checkout(string provider,Guid paymentId,CancellationToken ct)
    {
        var user=await auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value),ct);
        if(string.Equals(provider,"PAYOS",StringComparison.OrdinalIgnoreCase))return Ok(ApiResponse<PayOsCheckoutDto>.Ok(await payos.BeginForPaymentAsync(user,paymentId,ct)));
        return Ok(ApiResponse<OnlineCheckoutResult>.Ok(await payments.BeginAsync(user,paymentId,provider,ct)));
    }
    [AllowAnonymous,HttpPost("{provider}/webhook"),RequestSizeLimit(32768),EnableRateLimiting("payment-webhook")]
    public async Task<IActionResult> Notification(string provider,CancellationToken ct)
    {
        using var reader=new StreamReader(Request.Body);var body=await reader.ReadToEndAsync(ct);
        var headers=Request.Headers.ToDictionary(h=>h.Key,h=>h.Value.ToString(),StringComparer.OrdinalIgnoreCase);
        if(string.Equals(provider,"PAYOS",StringComparison.OrdinalIgnoreCase)){await payos.NotifyAsync(body,ct);return Ok(new{success=true});}
        return Ok(ApiResponse<OnlineNotificationResult>.Ok(await payments.NotifyAsync(provider,body,headers,ct)));
    }
    [Authorize,HttpPost("payos/orders/{orderId:guid}/checkout")]
    public async Task<IActionResult> PayOsCheckout(Guid orderId,CancellationToken ct)=>Ok(ApiResponse<PayOsCheckoutDto>.Ok(await payos.BeginAsync(await UserId(ct),orderId,ct)));
    [Authorize,HttpGet("payos/orders/{orderId:guid}")]
    public async Task<IActionResult> PayOsState(Guid orderId,CancellationToken ct)=>Ok(ApiResponse<PayOsCheckoutDto>.Ok(await payos.ReadAsync(await UserId(ct),orderId,ct)));
    [Authorize,HttpPost("payos/orders/{orderId:guid}/refresh"),EnableRateLimiting("payment-webhook")]
    public async Task<IActionResult> PayOsRefresh(Guid orderId,CancellationToken ct)=>Ok(ApiResponse<PayOsCheckoutDto>.Ok(await payos.RefreshAsync(await UserId(ct),orderId,ct)));
    private Task<Guid> UserId(CancellationToken ct)=>auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value),ct);
    [Authorize,HttpPost("payos/orders/{orderId:guid}/abandon")]
    public async Task<IActionResult> AbandonPayOs(Guid orderId,[FromServices] IOrderService orders,CancellationToken ct)
    {
        var user=await UserId(ct);
        await orders.AbandonPayOsCheckoutAsync(user,orderId,ct);
        return Ok(ApiResponse<PayOsCheckoutDto>.Ok(await payos.ReadAsync(user,orderId,ct)));
    }
    [Authorize(Roles="Admin,SuperAdmin"),HttpPost("refunds/{id:guid}/execute")]
    public async Task<IActionResult> Refund(Guid id,OnlineRefundExecution input,CancellationToken ct)
        =>Ok(ApiResponse<OnlineRefundResult>.Ok(await payments.RefundAsync(Guid.Parse(User.FindFirst("sub")!.Value),id,input.RestockReturnedItems,ct)));
}
public sealed record OnlineRefundExecution(bool RestockReturnedItems=false);
