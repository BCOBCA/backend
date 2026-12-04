using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize, Route("api/seller/affiliate")]
public sealed class SellerAffiliateController(AffiliateManagementService management) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("products")]
    public async Task<IActionResult> Products([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<ManagedAffiliateProductDto>>.Ok(await management.ProductsAsync(Actor, query, false, ct)));
    [HttpPut("products/{id:guid}")]
    public async Task<IActionResult> Enroll(Guid id, AffiliateEnrollmentRequest input, CancellationToken ct) { await management.EnrollAsync(Actor, id, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("products/{id:guid}/history")]
    public async Task<IActionResult> History(Guid id, [FromQuery] CatalogQuery query, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, CancellationToken ct)
        => Ok(ApiResponse<PageResult<AffiliateProductHistoryDto>>.Ok(await management.ProductHistoryAsync(Actor, id, query, from, to, ct)));
    [HttpPost("products/bulk")]
    public async Task<IActionResult> Bulk(AffiliateBulkEnrollmentRequest input, CancellationToken ct) { await management.BulkEnrollAsync(Actor, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] Guid? storeId, CancellationToken ct) => Ok(ApiResponse<AffiliateManagementSummaryDto>.Ok(await management.SummaryAsync(Actor, storeId, false, ct)));
    [HttpGet("orders"), HttpGet("commissions")]
    public async Task<IActionResult> Orders([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<ManagedAffiliateOrderDto>>.Ok(await management.OrdersAsync(Actor, query, false, ct)));
}

[ApiController, Authorize(Roles = "Admin,SuperAdmin"), Route("api/admin/affiliate")]
public sealed class AdminAffiliateController(AffiliateManagementService management) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("targets")]
    public async Task<IActionResult> Targets([FromQuery] string scope, [FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<AffiliateTargetDto>>.Ok(await management.TargetsAsync(Actor, scope, query, ct)));
    [HttpGet("products")]
    public async Task<IActionResult> Products([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<ManagedAffiliateProductDto>>.Ok(await management.ProductsAsync(Actor, query, true, ct)));
    [HttpPut("products/{id:guid}/suspension")]
    public async Task<IActionResult> Suspend(Guid id, AffiliateSuspensionRequest input, CancellationToken ct) { await management.SuspendAsync(Actor, id, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPut("stores/{id:guid}/suspension")]
    public async Task<IActionResult> SuspendStore(Guid id, AffiliateSuspensionRequest input, CancellationToken ct) { await management.SuspendStoreAsync(Actor, id, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] Guid? storeId, CancellationToken ct) => Ok(ApiResponse<AffiliateManagementSummaryDto>.Ok(await management.SummaryAsync(Actor, storeId, true, ct)));
    [HttpGet("orders"), HttpGet("commissions")]
    public async Task<IActionResult> Orders([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<ManagedAffiliateOrderDto>>.Ok(await management.OrdersAsync(Actor, query, true, ct)));
    [HttpGet("sponsorships")]
    public async Task<IActionResult> Sponsorships([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<AffiliateSponsorshipDto>>.Ok(await management.SponsorshipsAsync(Actor, query, ct)));
    [HttpPost("sponsorships")]
    public async Task<IActionResult> Create(AffiliateSponsorshipRequest input, CancellationToken ct) => Ok(ApiResponse<object>.Ok(new { Id = await management.SaveSponsorshipAsync(Actor, null, input, ct) }));
    [HttpPut("sponsorships/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, AffiliateSponsorshipRequest input, CancellationToken ct) => Ok(ApiResponse<object>.Ok(new { Id = await management.SaveSponsorshipAsync(Actor, id, input, ct) }));
}
