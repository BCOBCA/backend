using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize, Route("api/orders/{id:guid}/return-window")]
public sealed class OrderReturnWindowController(ISellerWalletService wallet, IAuthService auth) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Window(Guid id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(ApiResponse<ReturnWindowDto>.Ok(await wallet.BuyerReturnWindowAsync(await auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value), ct), id, ct)));
    }
}
