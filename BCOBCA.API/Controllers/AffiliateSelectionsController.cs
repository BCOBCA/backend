using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize, Route("api/affiliate/selections")]
public sealed class AffiliateSelectionsController(AffiliateSelectionService selections, IAuthService auth) : ControllerBase
{
    private Task<Guid> UserId(CancellationToken ct) => auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value), ct);
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] CatalogQuery query, CancellationToken ct) => Ok(ApiResponse<PageResult<AffiliateProductDto>>.Ok(await selections.ListAsync(await UserId(ct), query, ct)));
    [HttpPut("{productId:guid}")]
    public async Task<IActionResult> Add(Guid productId, CancellationToken ct) { await selections.SetAsync(await UserId(ct), productId, true, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpDelete("{productId:guid}")]
    public async Task<IActionResult> Remove(Guid productId, CancellationToken ct) { await selections.SetAsync(await UserId(ct), productId, false, ct); return Ok(ApiResponse<object>.Ok(new { })); }
}
