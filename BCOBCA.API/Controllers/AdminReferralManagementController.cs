using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace BCOBCA.API.Controllers;

[ApiController, Authorize(Roles = "Admin,SuperAdmin"), Route("api/admin/referral-management")]
public sealed class AdminReferralManagementController(ReferralService referrals) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("overview")] public async Task<IActionResult> Overview([FromQuery] int? year, CancellationToken ct) => Ok(ApiResponse<ReferralOverviewDto>.Ok(await referrals.ManagementOverviewAsync(Actor, year, ct)));
    [HttpGet("leaderboard")] public async Task<IActionResult> Leaderboard([FromQuery] ReferralManagementQuery q, CancellationToken ct) => Ok(ApiResponse<PageResult<ReferralManagementEntryDto>>.Ok(await referrals.ManagementLeaderboardAsync(Actor, q, ct)));
    [HttpGet("grants")] public async Task<IActionResult> Grants([FromQuery] ReferralManagementQuery q, CancellationToken ct) => Ok(ApiResponse<ReferralManagementGrantsDto>.Ok(await referrals.ManagementGrantsAsync(Actor, q, ct)));
    [HttpGet("referrers/{id:guid}")] public async Task<IActionResult> Referrer(Guid id, [FromQuery] string? month, [FromQuery] int? year, CancellationToken ct) => Ok(ApiResponse<ReferralReferrerDetailDto>.Ok(await referrals.ManagementReferrerAsync(Actor, id, month, year, ct)));
    [HttpGet("referrers/{id:guid}/referrals")] public async Task<IActionResult> Invited(Guid id, [FromQuery] ReferralManagementQuery q, CancellationToken ct) => Ok(ApiResponse<PageResult<ReferralInvitedUserDto>>.Ok(await referrals.ManagementInvitedAsync(Actor, id, q, ct)));
    [HttpGet("referrers/{id:guid}/rewards")] public async Task<IActionResult> Rewards(Guid id, [FromQuery] ReferralManagementQuery q, CancellationToken ct) => Ok(ApiResponse<PageResult<ReferralGrantDto>>.Ok(await referrals.ManagementUserRewardsAsync(Actor, id, q, ct)));
    [HttpGet("referrals/{id:guid}")] public async Task<IActionResult> Referral(Guid id, CancellationToken ct) => Ok(ApiResponse<ReferralManagementDetailDto>.Ok(await referrals.ManagementReferralAsync(Actor, id, ct)));
}
