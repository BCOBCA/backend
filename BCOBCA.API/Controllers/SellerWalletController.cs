using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize, Route("api/seller/stores/{storeId:guid}")]
public sealed class SellerWalletController(ISellerWalletService wallet) : ControllerBase
{
    private Guid AccountId => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("wallet")]
    public async Task<IActionResult> Wallet(Guid storeId, [FromQuery] CatalogQuery query, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(ApiResponse<SellerWalletDto>.Ok(await wallet.WalletAsync(AccountId, storeId, query, ct)));
    }
    [HttpGet("returns")]
    public async Task<IActionResult> Returns(Guid storeId, [FromQuery] CatalogQuery query, [FromQuery] Guid? orderId, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(ApiResponse<PageResult<SellerReturnDto>>.Ok(await wallet.ReturnsAsync(AccountId, storeId, orderId, query, ct)));
    }
    [HttpGet("orders/{id:guid}/return-window")]
    public async Task<IActionResult> Window(Guid storeId, Guid id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(ApiResponse<ReturnWindowDto>.Ok(await wallet.SellerReturnWindowAsync(AccountId, storeId, id, ct)));
    }
}
