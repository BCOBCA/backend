using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Route("api/referrals")]
public sealed class ReferralsController(ReferralService referrals, IAuthService auth) : ControllerBase
{
    private Task<Guid> UserId(CancellationToken ct) => auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value), ct);
    [HttpGet("program")]
    public async Task<IActionResult> Program([FromQuery] string? month, CancellationToken ct, [FromQuery] string periodType = ReferralProgramRules.LegacyMonthly) => Ok(ApiResponse<ReferralProgramDto>.Ok(await referrals.ProgramAsync(month, ct, periodType)));
    [HttpGet("leaderboard")]
    public async Task<IActionResult> Leaderboard([FromQuery] string? month, [FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string periodType = ReferralProgramRules.LegacyMonthly) => Ok(ApiResponse<ReferralLeaderboardDto>.Ok(await referrals.LeaderboardAsync(User.Identity?.IsAuthenticated == true ? await UserId(ct) : null, month, query, ct, periodType)));
    [Authorize, HttpGet("me")]
    public async Task<IActionResult> Me([FromQuery] string? month, CancellationToken ct, [FromQuery] string periodType = ReferralProgramRules.LegacyMonthly) => Ok(ApiResponse<ReferralMeDto>.Ok(await referrals.MeAsync(await UserId(ct), month, ct, periodType)));
    [Authorize, HttpGet("invitation")]
    public async Task<IActionResult> Invitation(CancellationToken ct) => Ok(ApiResponse<AffiliateInvitationDto>.Ok(await referrals.InvitationAsync(await UserId(ct), ct)));
    [Authorize, HttpPost("participations")]
    public async Task<IActionResult> Participate(ReferralParticipationRequest input, CancellationToken ct) { await referrals.ParticipateAsync(await UserId(ct), input.Month, ct, input.PeriodType); return Ok(ApiResponse<object>.Ok(new { })); }
    [Authorize, HttpGet("history")]
    public async Task<IActionResult> History([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<ReferralHistoryDto>>.Ok(await referrals.HistoryAsync(await UserId(ct), query, ct)));
    [Authorize, HttpGet("history-summary")]
    public async Task<IActionResult> HistorySummary(CancellationToken ct) => Ok(ApiResponse<ReferralHistorySummaryDto>.Ok(await referrals.HistorySummaryAsync(await UserId(ct), ct)));
    [Authorize, HttpGet("reward-history")]
    public async Task<IActionResult> RewardHistory([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<ReferralRewardMonthDto>>.Ok(await referrals.RewardHistoryAsync(await UserId(ct), query, ct)));
    [Authorize, HttpGet("reward-vouchers")]
    public async Task<IActionResult> RewardVouchers([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string periodType = ReferralProgramRules.MonthlyTop) => Ok(ApiResponse<PageResult<ReferralReceivedVoucherDto>>.Ok(await referrals.ReceivedVouchersAsync(await UserId(ct), query, ct, periodType)));
    [Authorize, HttpGet("rewards")]
    public async Task<IActionResult> Rewards([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<ReferralGrantDto>>.Ok(await referrals.RewardsAsync(await UserId(ct), null, query, ct)));
}

[ApiController, Authorize(Roles = "Admin,SuperAdmin"), Route("api/admin")]
public sealed class AdminReferralsController(ReferralService referrals) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("referral-reward-templates")]
    public async Task<IActionResult> RewardTemplates(CancellationToken ct) => Ok(ApiResponse<IReadOnlyList<ReferralRewardTemplateDto>>.Ok(await referrals.RewardTemplatesAsync(Actor, ct)));
    [HttpGet("referral-reward-templates/search")]
    public async Task<IActionResult> SearchRewardTemplates([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] bool privateOnly = true)
        => Ok(ApiResponse<PageResult<ReferralRewardTemplateDto>>.Ok(await referrals.SearchRewardTemplatesAsync(Actor, query, privateOnly, ct)));
    [HttpPost("referral-reward-templates")]
    public async Task<IActionResult> CreateRewardTemplate(ReferralRewardTemplateRequest input, CancellationToken ct) => StatusCode(201, ApiResponse<ReferralRewardTemplateDto>.Ok(await referrals.SaveRewardTemplateAsync(Actor, null, input, ct)));
    [HttpPut("referral-reward-templates/{id:guid}")]
    public async Task<IActionResult> UpdateRewardTemplate(Guid id, ReferralRewardTemplateRequest input, CancellationToken ct) => Ok(ApiResponse<ReferralRewardTemplateDto>.Ok(await referrals.SaveRewardTemplateAsync(Actor, id, input, ct)));
    [HttpGet("referral-periods")]
    public async Task<IActionResult> Periods([FromQuery] CatalogQuery query, CancellationToken ct, [FromQuery] string? periodType = null) => Ok(ApiResponse<PageResult<object>>.Ok(await referrals.PeriodsAsync(Actor, query, ct, periodType)));
    [HttpPost("referral-periods")]
    public async Task<IActionResult> Create(CreateReferralPeriodRequest input, CancellationToken ct) => StatusCode(201, ApiResponse<ResourceIdDto>.Ok(new(await referrals.CreatePeriodAsync(Actor, input.Month, ct, input.PeriodType))));
    [HttpGet("referral-periods/{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct) => Ok(ApiResponse<object>.Ok(await referrals.PeriodDetailAsync(Actor, id, ct)));
    [HttpPut("referral-periods/{id:guid}/configuration")]
    public async Task<IActionResult> Configure(Guid id, ReferralConfigurationRequest input, CancellationToken ct) { await referrals.ConfigureAsync(Actor, id, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPost("referral-periods/{id:guid}/publication")]
    public async Task<IActionResult> Publish(Guid id, CancellationToken ct) { await referrals.PublishAsync(Actor, id, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPost("referral-periods/{id:guid}/closure")]
    public async Task<IActionResult> Close(Guid id, CancellationToken ct) { await referrals.CloseAsync(Actor, id, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("referral-periods/{id:guid}/results")]
    public async Task<IActionResult> Results(Guid id, [FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<ReferralLeaderboardDto>.Ok(await referrals.ResultsAsync(Actor, id, query, ct)));
    [HttpGet("referral-periods/{id:guid}/grants")]
    public async Task<IActionResult> Grants(Guid id, [FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<ReferralGrantDto>>.Ok(await referrals.RewardsAsync(null, id, query, ct)));
    [HttpPost("referral-grants/{id:guid}/retries")]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct) { await referrals.RetryGrantAsync(Actor, id, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("referrals")]
    public async Task<IActionResult> Referrals([FromQuery] Guid? periodId, [FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<object>>.Ok(await referrals.AdminReferralsAsync(Actor, periodId, query, ct)));
    [HttpPost("referrals/{id:guid}/reviews")]
    public async Task<IActionResult> Review(Guid id, ReferralReviewRequest input, CancellationToken ct) { await referrals.ReviewAsync(Actor, id, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
}
