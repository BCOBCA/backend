using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize, Route("api")]
public sealed class FinanceController(IFinanceService finance, IAuthService auth) : ControllerBase
{
    private Guid AccountId => Guid.Parse(User.FindFirst("sub")!.Value);
    private Task<Guid> UserId(CancellationToken ct) => auth.GetUserIdAsync(AccountId, ct);
    [HttpPost("affiliate/withdrawals")]
    public Task<IActionResult> Withdraw(WithdrawalRequest input, CancellationToken ct) => throw new BusinessException("Ví Affiliate chỉ chuyển tiền sang ví người dùng. Vui lòng rút tiền từ ví người dùng.", 409);
    [HttpGet("affiliate/withdrawals")]
    public async Task<IActionResult> Withdrawals([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string period = "all") => Ok(ApiResponse<PageResult<WithdrawalDto>>.Ok(await finance.WithdrawalsAsync(await UserId(ct), query, ct, period)));
    [HttpGet("affiliate/transactions")]
    public async Task<IActionResult> Transactions([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string period = "all", [FromQuery] string transactionType = "all") => Ok(ApiResponse<PageResult<WalletTransactionDto>>.Ok(await finance.TransactionsAsync(await UserId(ct), query, ct, period, transactionType)));
    [HttpGet("affiliate/commissions")]
    public async Task<IActionResult> Commissions([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<CommissionDto>>.Ok(await finance.CommissionsAsync(await UserId(ct), query, ct)));
    [HttpGet("affiliate/wallet-history")]
    public async Task<IActionResult> WalletHistory([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string period = "all", [FromQuery] string kind = "all") => Ok(ApiResponse<PageResult<AffiliateWalletHistoryDto>>.Ok(await finance.WalletHistoryAsync(await UserId(ct), query, ct, period, kind)));
    [HttpGet("affiliate/leaderboard")]
    public async Task<IActionResult> Leaderboard([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string period = "all") => Ok(ApiResponse<LeaderboardPageDto>.Ok(await finance.LeaderboardAsync(query, ct, period, await UserId(ct))));
    [Authorize(Roles = "Admin,SuperAdmin"), HttpPost("admin/affiliate/commissions/{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, CancellationToken ct) { await finance.ApproveCommissionAsync(AccountId, id, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [Authorize(Roles = "Admin,SuperAdmin"), HttpGet("admin/wallet/withdrawals")]
    public async Task<IActionResult> AdminUserWithdrawals([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<WithdrawalDto>>.Ok(await finance.AdminUserWithdrawalsAsync(AccountId, query, ct)));
    [Authorize(Roles = "Admin,SuperAdmin"), HttpPut("admin/affiliate/withdrawals/{id:guid}/status"), HttpPut("admin/wallet/withdrawals/{id:guid}/status")]
    public async Task<IActionResult> WithdrawalStatus(Guid id, WithdrawalStatusRequest input, CancellationToken ct) { await finance.SetWithdrawalStatusAsync(AccountId, id, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [Authorize(Roles = "Admin,SuperAdmin"), HttpGet("admin/affiliate/withdrawals/{id:guid}/bank-details"), HttpGet("admin/wallet/withdrawals/{id:guid}/bank-details")]
    public async Task<IActionResult> Bank(Guid id, CancellationToken ct) { Response.Headers.CacheControl = "no-store"; return Ok(ApiResponse<BankDetailsDto>.Ok(await finance.BankDetailsAsync(AccountId, id, ct))); }
    [Authorize(Roles = "Admin,SuperAdmin"), HttpPut("admin/wallet/withdrawals/{id:guid}/proof"), RequestSizeLimit(7200000)]
    public async Task<IActionResult> SaveProof(Guid id, WithdrawalProofRequest input, CancellationToken ct) { await finance.SaveWithdrawalProofAsync(AccountId, id, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [Authorize(Roles = "Admin,SuperAdmin"), HttpGet("admin/wallet/withdrawals/{id:guid}/proof")]
    public async Task<IActionResult> Proof(Guid id, CancellationToken ct) { Response.Headers.CacheControl = "no-store"; return Ok(ApiResponse<WithdrawalProofDto>.Ok(await finance.WithdrawalProofAsync(AccountId, id, ct))); }
}
