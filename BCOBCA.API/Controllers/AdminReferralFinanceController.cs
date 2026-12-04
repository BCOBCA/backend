using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize(Roles = "Admin,SuperAdmin"), Route("api/admin/finance/referral-rewards"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminReferralFinanceController(AdminFinanceService reports) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Report([FromQuery] FinancePeriod query, CancellationToken ct)
        => Ok(ApiResponse<ReferralFinanceReportDto>.Ok(await reports.ReferralRewardsAsync(Guid.Parse(User.FindFirst("sub")!.Value), query, ct)));
}
