using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize(Roles = "Admin,SuperAdmin"), Route("api/admin/platform-wallet"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlatformWalletController(PlatformWalletService wallet) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpPost("funding/{kind}/{id:guid}")]
    public async Task<IActionResult> Fund(string kind,Guid id,CancellationToken ct)
    { await wallet.FundLegacyAsync(Actor,kind,id,ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPost("entries/{id:guid}/reverse")]
    public async Task<IActionResult> Reverse(Guid id,PlatformWalletCorrection input,CancellationToken ct)
    { await wallet.ReverseEntryAsync(Actor,id,input.Reason,ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPost("cash-receipts")]
    public async Task<IActionResult> Receipt(PlatformWalletCashInput input,CancellationToken ct)
    { await wallet.RecordCashReceiptAsync(Actor,input,ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet]
    public async Task<IActionResult> Overview(DateOnly from, DateOnly to, CancellationToken ct) => Ok(ApiResponse<PlatformWalletOverview>.Ok(await wallet.OverviewAsync(Actor, from, to, ct)));
    [HttpGet("transactions")]
    public async Task<IActionResult> Transactions(DateOnly from, DateOnly to, CancellationToken ct, int page = 1, int pageSize = 20, string type = "ALL", string search = "")
        => Ok(ApiResponse<PageResult<PlatformWalletRow>>.Ok(await wallet.TransactionsAsync(Actor, from, to, page, pageSize, type, search, ct)));
    [HttpPut("bank")]
    public async Task<IActionResult> Bank(PlatformWalletBank input, CancellationToken ct) { await wallet.SaveBankAsync(Actor, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPost("requests")]
    public async Task<IActionResult> Create(PlatformWalletCommand input, CancellationToken ct) => Ok(ApiResponse<PlatformWalletRequestDto>.Ok(await wallet.CreateRequestAsync(Actor, input, ct)));
    [HttpPost("requests/{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, PlatformWalletConfirm input, CancellationToken ct) => Ok(ApiResponse<PlatformWalletRequestDto>.Ok(await wallet.ConfirmAsync(Actor, id, input.TransferReference, ct)));
    [HttpPost("requests/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct) { await wallet.CancelAsync(Actor, id, ct); return Ok(ApiResponse<object>.Ok(new { })); }
}
