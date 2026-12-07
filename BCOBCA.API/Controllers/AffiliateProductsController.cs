using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize, Route("api/affiliate/products")]
public sealed class AffiliateProductsController(IAffiliateCatalogService catalog, IAuthService auth) : ControllerBase
{
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Products([FromQuery] CatalogQuery query, CancellationToken ct)
    {
        Guid? userId = User.Identity?.IsAuthenticated == true ? await auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value), ct) : null;
        return Ok(ApiResponse<PageResult<AffiliateProductDto>>.Ok(await catalog.ProductsAsync(userId, query, ct)));
    }
}

[ApiController, Authorize, Route("api/affiliate/orders")]
public sealed class AffiliateOrdersController(AffiliateManagementService management, IAuthService auth) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Orders([FromQuery] CatalogQuery query, CancellationToken ct)
    {
        var userId = await auth.GetUserIdAsync(Guid.Parse(User.FindFirst("sub")!.Value), ct);
        return Ok(ApiResponse<PageResult<ManagedAffiliateOrderDto>>.Ok(await management.UserOrdersAsync(userId, query, ct)));
    }
}
