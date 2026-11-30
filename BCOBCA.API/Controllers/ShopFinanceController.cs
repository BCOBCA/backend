using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController,Authorize,Route("api/seller/stores/{storeId:guid}")]
public sealed class ShopFinanceController(MarketplaceLedgerService ledger,AfterSalesService cases) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("finance-settings")]
    public async Task<IActionResult> Settings(Guid storeId,CancellationToken ct)
    { await ledger.OwnStoreAsync(Actor,storeId,ct);return Ok(ApiResponse<FinanceSettingsDto>.Ok(await ledger.SettingsAsync(ct))); }
    [HttpPost("withdrawals")]
    public async Task<IActionResult> Withdraw(Guid storeId,ShopWithdrawalInput input,CancellationToken ct)
        => StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await ledger.WithdrawAsync(Actor,storeId,Request.Headers["Idempotency-Key"].ToString(),input,ct))));
    [HttpGet("withdrawals")]
    public async Task<IActionResult> Withdrawals(Guid storeId,[FromQuery] CatalogQuery q,CancellationToken ct)
    { Response.Headers.CacheControl = "no-store";return Ok(ApiResponse<PageResult<ShopWithdrawalDto>>.Ok(await ledger.WithdrawalsAsync(Actor,storeId,q,ct))); }
    [HttpGet("returns/{id:guid}")]
    public async Task<IActionResult> Return(Guid storeId,Guid id,CancellationToken ct) => Ok(ApiResponse<ReturnCaseDto>.Ok(await cases.DetailAsync(Actor,id,storeId,false,ct)));
    [HttpPost("returns/{id:guid}/messages")]
    public async Task<IActionResult> Message(Guid storeId,Guid id,AfterSalesMessageInput input,CancellationToken ct)
    { await cases.MessageAsync(Actor,id,storeId,false,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPut("returns/{id:guid}/decision")]
    public async Task<IActionResult> Decide(Guid storeId,Guid id,ShopReturnDecision input,CancellationToken ct)
    { await cases.DecideAsync(Actor,storeId,id,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPut("returns/{id:guid}/inspection")]
    public async Task<IActionResult> Inspect(Guid storeId,Guid id,ReturnInspectionInput input,CancellationToken ct)
    { await cases.InspectAsync(Actor,storeId,id,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
}
