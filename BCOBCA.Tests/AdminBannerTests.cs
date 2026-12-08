using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed class AdminBannerTests
{
    [Fact]
    public async Task AdminCanListAllSchedulesAddAndDeletePublicBannerWithAudit()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);
            await db.Banners.ExecuteDeleteAsync();
            var actor = new Account { Email = "banner-manager@example.test", Role = "Admin", Status = 1 };
            db.Add(actor); await db.SaveChangesAsync();
            var service = new AdminCatalogService(new CommerceStore(db));
            var now = DateTimeOffset.UtcNow;
            var visible = await service.SaveBannerAsync(actor.Id, null, new("https://example.test/visible.png", "", now.AddHours(-1), now.AddDays(1)), default);
            await service.SaveBannerAsync(actor.Id, null, new("https://example.test/future.png", "", now.AddDays(1), now.AddDays(2)), default);
            await service.SaveBannerAsync(actor.Id, null, new("https://example.test/inactive.png", "", now.AddHours(-2), now.AddDays(1), false), default);
            await service.SaveBannerAsync(actor.Id, null, new("https://example.test/expired.png", "", now.AddDays(-2), now.AddDays(-1)), default);
            var page = await service.BannersAsync(actor.Id, new(PageSize: 2), default);
            Assert.Equal(4, page.TotalItems); Assert.Equal(2, page.TotalPages); Assert.Equal(2, page.Items.Count);
            Assert.Equal("https://example.test/future.png", page.Items[0].ImageUrl);
            var next = await service.BannersAsync(actor.Id, new(Page: 2, PageSize: 2), default);
            Assert.Equal(4, page.Items.Concat(next.Items).Select(b => b.Id).Distinct().Count());
            var catalog = new CatalogService(new CommerceStore(db));
            Assert.Equal(visible, Assert.Single(await catalog.BannersAsync(default)).Id);
            await service.DeleteBannerAsync(actor.Id, visible, default);
            Assert.Empty(await catalog.BannersAsync(default));
            Assert.False(await db.Banners.AnyAsync(b => b.Id == visible));
            Assert.True(await db.Set<AuditLog>().AnyAsync(a => a.AccountId == actor.Id && a.EntityType == "Banner" && a.EntityId == visible && a.Action == "DELETE"));
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => service.DeleteBannerAsync(actor.Id, visible, default))).StatusCode);
            actor.Role = "Customer"; await db.SaveChangesAsync();
            Assert.Equal(403, (await Assert.ThrowsAsync<BusinessException>(() => service.BannersAsync(actor.Id, new(), default))).StatusCode);
            Assert.Equal(403, (await Assert.ThrowsAsync<BusinessException>(() => service.DeleteBannerAsync(actor.Id, next.Items[0].Id, default))).StatusCode);
            Assert.Equal(3, await db.Banners.CountAsync());
        });
    }
}
