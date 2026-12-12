using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController,Authorize(Roles="Admin,SuperAdmin"),Route("api/admin/shipments")]
public sealed class ShipmentReviewController(GhnFulfillmentService shipping):ControllerBase
{
    [HttpPost("{id:guid}/recheck")]
    public async Task<IActionResult> Recheck(Guid id,CancellationToken ct)
    { await shipping.RequestStatusCheckAsync(Guid.Parse(User.FindFirst("sub")!.Value),id,ct);return Ok(ApiResponse<object>.Ok(new{})); }
}
