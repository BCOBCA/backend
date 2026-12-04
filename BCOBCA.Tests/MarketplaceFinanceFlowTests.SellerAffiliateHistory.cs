using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task SellerAffiliateHistoryPreservesBeforeAfterAndScopesProductOwner()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            db.Users.Add(new User { AccountId = f.Owner.Id, FullName = "Chủ shop lịch sử", ReferralCode = "HISTORYOWNER" }); await db.SaveChangesAsync();
            var service = new AffiliateManagementService(f.Repo);
            await service.EnrollAsync(f.Owner.Id, f.Product.Id, new(true, .10m, 0), default);
            await service.BulkEnrollAsync(f.Owner.Id, new([f.Product.Id], false, 0), default);
            db.Set<AuditLog>().Add(new() { AccountId = f.Owner.Id, EntityType = "AffiliateProductProgram", EntityId = Guid.NewGuid(), Action = "SELLER_AFFILIATE_CONFIGURATION", Details = "{}", CreatedAt = DateTimeOffset.UtcNow }); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var result = await service.ProductHistoryAsync(f.Owner.Id, f.Product.Id, new(), null, null, default);
            Assert.Equal(2, result.TotalItems); var changed = result.Items.Single(x => x.NewEnabled == true);
            Assert.False(changed.OldEnabled); Assert.Null(changed.OldShopCommissionRate); Assert.Equal(.10m, changed.NewShopCommissionRate); Assert.Equal(0, changed.OldRevision); Assert.Equal(1, changed.NewRevision); Assert.Equal("Chủ shop lịch sử", changed.ActorDisplayName);
            var disabled = result.Items.Single(x => x.NewEnabled == false); Assert.True(disabled.OldEnabled); Assert.Equal(.10m, disabled.OldShopCommissionRate); Assert.Equal(.10m, disabled.NewShopCommissionRate); Assert.True(disabled.IsBulk);
            await Assert.ThrowsAsync<BusinessException>(() => service.ProductHistoryAsync(f.BuyerAccount.Id, f.Product.Id, new(), null, null, default));
        });
    }

    [Fact]
    public async Task SellerAffiliateHistoryPaginatesFiltersAndDoesNotInventLegacyBeforeValues()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(); var now = DateTimeOffset.UtcNow;
            db.Set<AuditLog>().AddRange(
                new() { AccountId = f.Owner.Id, EntityType = "AffiliateProductProgram", EntityId = f.Product.Id, Action = "SELLER_AFFILIATE_CONFIGURATION", Details = JsonSerializer.Serialize(new { enabled = true, ShopCommissionRate = .08m, AffiliateRevision = 2 }), CreatedAt = now.AddDays(-2) },
                new() { AccountId = f.Admin.Id, EntityType = "AffiliateProductProgram", EntityId = f.Product.Id, Action = "ADMIN_AFFILIATE_SUSPENSION", Details = JsonSerializer.Serialize(new { Suspended = true, Reason = "Kiểm tra bằng chứng", ExpectedRevision = 2 }), CreatedAt = now });
            await db.SaveChangesAsync(); var service = new AffiliateManagementService(f.Repo);
            var page = await service.ProductHistoryAsync(f.Owner.Id, f.Product.Id, new(PageSize: 1), null, null, default); Assert.Equal(2, page.TotalItems); Assert.Single(page.Items); Assert.Equal("ADMIN_AFFILIATE_SUSPENSION", page.Items[0].Action); Assert.Equal("Kiểm tra bằng chứng", page.Items[0].Reason);
            var legacy = Assert.Single((await service.ProductHistoryAsync(f.Owner.Id, f.Product.Id, new(Status: "SELLER_AFFILIATE_CONFIGURATION"), null, null, default)).Items);
            Assert.Null(legacy.OldEnabled); Assert.Null(legacy.OldShopCommissionRate); Assert.Null(legacy.OldRevision); Assert.True(legacy.NewEnabled); Assert.Equal(.08m, legacy.NewShopCommissionRate); Assert.Equal(2, legacy.NewRevision);
            Assert.Single((await service.ProductHistoryAsync(f.Owner.Id, f.Product.Id, new(), now.AddDays(-1), now.AddDays(1), default)).Items);
            Assert.Empty((await service.ProductHistoryAsync(f.Owner.Id, f.Product.Id, new(Search: "không có"), null, null, default)).Items);
            await Assert.ThrowsAsync<BusinessException>(() => service.ProductHistoryAsync(f.Owner.Id, f.Product.Id, new(Status: "FORGED"), null, null, default));
            await Assert.ThrowsAsync<BusinessException>(() => service.ProductHistoryAsync(f.Owner.Id, f.Product.Id, new(), now, now.AddDays(-1), default));
        });
    }
}
