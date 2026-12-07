using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize, Route("api/wallet")]
public sealed class UserWalletController(IUserWalletService wallets, IAuthService auth) : ControllerBase
{
    private Task<Guid> UserId(CancellationToken ct) => auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value), ct);
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(ApiResponse<UserWalletDto>.Ok(await wallets.GetAsync(await UserId(ct), ct)));
    [HttpPost("affiliate-transfers")]
    public async Task<IActionResult> Transfer(AffiliateWalletTransferRequest input, CancellationToken ct) => StatusCode(201, ApiResponse<ResourceIdDto>.Ok(new(await wallets.TransferAffiliateAsync(await UserId(ct), Request.Headers["Idempotency-Key"].ToString(), input, ct))));
    [HttpGet("transactions")]
    public async Task<IActionResult> Transactions([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string period = "all", [FromQuery] string transactionType = "all") => Ok(ApiResponse<PageResult<WalletTransactionDto>>.Ok(await wallets.TransactionsAsync(await UserId(ct), query, ct, period, transactionType)));
    [HttpGet("history")]
    public async Task<IActionResult> History([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string period = "all", [FromQuery] string direction = "all") => Ok(ApiResponse<PageResult<UserWalletHistoryDto>>.Ok(await wallets.HistoryAsync(await UserId(ct), query, ct, period, direction)));
    [HttpPost("withdrawals")]
    public async Task<IActionResult> Withdraw(WithdrawalRequest input, CancellationToken ct) => StatusCode(201, ApiResponse<ResourceIdDto>.Ok(new(await wallets.WithdrawAsync(await UserId(ct), Request.Headers["Idempotency-Key"].ToString(), input, ct))));
    [HttpGet("withdrawals")]
    public async Task<IActionResult> Withdrawals([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string period = "all") => Ok(ApiResponse<PageResult<WithdrawalDto>>.Ok(await wallets.WithdrawalsAsync(await UserId(ct), query, ct, period)));
}
