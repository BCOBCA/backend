using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize(Roles = "Admin,SuperAdmin"), Route("api/admin/referral-management/policies")]
public sealed class AdminReferralPoliciesController(ReferralService referrals) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(ApiResponse<ReferralPoliciesDto>.Ok(await referrals.PoliciesAsync(Actor, ct)));
    [HttpPost]
    public async Task<IActionResult> Create(ReferralPolicyRequest input, CancellationToken ct) => StatusCode(201, ApiResponse<ReferralPolicyDto>.Ok(await referrals.SavePolicyAsync(Actor, null, input, ct)));
    [HttpPost("presets")]
    public async Task<IActionResult> Presets(CancellationToken ct) => Ok(ApiResponse<IReadOnlyList<ReferralPolicyDto>>.Ok(await referrals.CreatePolicyPresetsAsync(Actor, ct)));
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, ReferralPolicyRequest input, CancellationToken ct) => Ok(ApiResponse<ReferralPolicyDto>.Ok(await referrals.SavePolicyAsync(Actor, id, input, ct)));
    [HttpPost("{id:guid}/publication")]
    public async Task<IActionResult> Publish(Guid id, ReferralPolicyRevisionRequest input, CancellationToken ct) => Ok(ApiResponse<ReferralPolicyDto>.Ok(await referrals.ChangePolicyStatusAsync(Actor, id, input.ExpectedRevision, true, ct)));
    [HttpPost("{id:guid}/apply-current")]
    public async Task<IActionResult> ApplyCurrent(Guid id, ReferralPolicyRevisionRequest input, CancellationToken ct) => Ok(ApiResponse<ReferralPolicyDto>.Ok(await referrals.ApplyPolicyToCurrentPeriodAsync(Actor, id, input.ExpectedRevision, ct)));
    [HttpPost("{id:guid}/cancellation")]
    public async Task<IActionResult> Cancel(Guid id, ReferralPolicyRevisionRequest input, CancellationToken ct) => Ok(ApiResponse<ReferralPolicyDto>.Ok(await referrals.ChangePolicyStatusAsync(Actor, id, input.ExpectedRevision, false, ct)));
}
