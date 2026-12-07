using System.Reflection;
using BCOBCA.API.Controllers;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BCOBCA.Tests;

public sealed class PublicAffiliateCatalogTests
{
    [Fact]
    public async Task AnonymousCatalogRequestDoesNotResolveAPrivateAccount()
    {
        var catalog = new GuestCatalog();
        var controller = new AffiliateProductsController(catalog, null!)
        { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        Assert.IsType<OkObjectResult>(await controller.Products(new(Program: "v2"), default));
        Assert.True(catalog.Called); Assert.Null(catalog.UserId);
        Assert.NotNull(typeof(AffiliateProductsController).GetMethod(nameof(AffiliateProductsController.Products))!.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.NotNull(typeof(AffiliateProductsController).GetCustomAttribute<AuthorizeAttribute>());
    }

    [Fact]
    public void PersonalSelectionsLinksAndOrdersRemainAuthenticated()
    {
        Assert.NotNull(typeof(AffiliateSelectionsController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.NotNull(typeof(AffiliateOrdersController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.NotNull(typeof(AffiliateLinksController).GetMethod(nameof(AffiliateLinksController.Create))!.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(typeof(AffiliateSelectionsController).GetMethod(nameof(AffiliateSelectionsController.Add))!.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    private sealed class GuestCatalog : IAffiliateCatalogService
    {
        public bool Called { get; private set; }
        public Guid? UserId { get; private set; }
        public Task<PageResult<AffiliateProductDto>> ProductsAsync(Guid? userId, CatalogQuery query, CancellationToken ct)
        { Called = true; UserId = userId; return Task.FromResult(new PageResult<AffiliateProductDto>([], 1, 12, 0)); }
    }
}
