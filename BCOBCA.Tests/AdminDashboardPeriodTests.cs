using System.Security.Claims;
using BCOBCA.API.Controllers;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BCOBCA.Tests;

public sealed class AdminDashboardPeriodTests
{
    [Fact]
    public async Task DefaultDashboardPeriodIsTheCurrentVietnamMonthAndExplicitDatesRemainSelected()
    {
        var service=new PeriodReader();
        var controller=new AdminDashboardController(service){ControllerContext=new ControllerContext{
            HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub",Guid.NewGuid().ToString())]))}}};
        var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
        await controller.Get(null,null,default);
        Assert.Equal((new DateOnly(today.Year,today.Month,1),today),service.Range);
        var end=new DateOnly(2026,11,20);
        await controller.Get(null,end,default);
        Assert.Equal((new DateOnly(2026,11,1),end),service.Range);
        await controller.Get(end.AddDays(-6),end,default);
        Assert.Equal((end.AddDays(-6),end),service.Range);
    }
    private sealed class PeriodReader:IAdminDashboardService
    {
        public (DateOnly From,DateOnly To) Range;
        public Task<AdminDashboardDto> GetAsync(Guid accountId,DateOnly from,DateOnly to,CancellationToken ct){Range=(from,to);return Task.FromResult<AdminDashboardDto>(null!);}
    }
}
