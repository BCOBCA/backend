using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BCOBCA.API.Controllers;

[ApiController,Route("api/payments/online"),ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class OnlinePaymentsController(OnlinePaymentService payments,IAuthService auth):ControllerBase
{
    [AllowAnonymous,HttpGet("capabilities")]
    public IActionResult Capabilities()=>Ok(ApiResponse<OnlinePaymentCapability[]>.Ok(payments.Capabilities()));
    [Authorize,HttpPost("{provider}/{paymentId:guid}/checkout")]
    public async Task<IActionResult> Checkout(string provider,Guid paymentId,CancellationToken ct)
    {
        var user=await auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value),ct);
        return Ok(ApiResponse<OnlineCheckoutResult>.Ok(await payments.BeginAsync(user,paymentId,provider,ct)));
    }
    [AllowAnonymous,HttpPost("{provider}/webhook"),RequestSizeLimit(32768),EnableRateLimiting("payment-webhook")]
    public async Task<IActionResult> Notification(string provider,CancellationToken ct)
    {
        using var reader=new StreamReader(Request.Body);var body=await reader.ReadToEndAsync(ct);
        var headers=Request.Headers.ToDictionary(h=>h.Key,h=>h.Value.ToString(),StringComparer.OrdinalIgnoreCase);
        return Ok(ApiResponse<OnlineNotificationResult>.Ok(await payments.NotifyAsync(provider,body,headers,ct)));
    }
    [Authorize(Roles="Admin,SuperAdmin"),HttpPost("refunds/{id:guid}/execute")]
    public async Task<IActionResult> Refund(Guid id,OnlineRefundExecution input,CancellationToken ct)
        =>Ok(ApiResponse<OnlineRefundResult>.Ok(await payments.RefundAsync(Guid.Parse(User.FindFirst("sub")!.Value),id,input.RestockReturnedItems,ct)));
}
public sealed record OnlineRefundExecution(bool RestockReturnedItems=false);
