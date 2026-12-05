using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize(Roles = "Admin,SuperAdmin"), Route("api/admin/referral-management")]
public sealed class AdminReferralAwardApprovalsController(ReferralService referrals) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("award-periods")]
    public async Task<IActionResult> Periods([FromQuery] string? periodType, [FromQuery] string? month, CancellationToken ct) => Ok(ApiResponse<IReadOnlyList<ReferralAwardPeriodDto>>.Ok(await referrals.AwardPeriodsAsync(Actor, periodType, month, ct)));
    [HttpGet("award-preview")]
    public async Task<IActionResult> Preview([FromQuery] Guid periodId, CancellationToken ct) => Ok(ApiResponse<ReferralAwardPreviewDto>.Ok(await referrals.AwardPreviewAsync(Actor, periodId, ct)));
    [HttpPost("award-approvals")]
    public async Task<IActionResult> Approve(ReferralAwardApprovalRequest input, CancellationToken ct) => Ok(ApiResponse<ReferralAwardPreviewDto>.Ok(await referrals.ApproveAwardsAsync(Actor, input, ct)));
}
