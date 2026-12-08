using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed class VoucherCatalogScopeTests
{
    [Fact]
    public async Task FiltersIssuerBeforeCountAndPaginationAndPreservesShopAndPrivateVisibility()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            // Exclude migration seed vouchers from this isolated scenario.
            await db.Set<Voucher>().ExecuteUpdateAsync(set => set.SetProperty(v => v.Status, "INACTIVE"));
            var account = new Account { Email = "voucher-scope@example.test", Role = "User", Status = 1 };
            var user = new User { AccountId = account.Id, ReferralCode = "SCOPE-TEST", DateOfBirth = new(2000, 1, 1) };
            var shop = new Store { OwnerAccountId = account.Id, Name = "Scope shop", Slug = "scope-shop", StoreType = 1, Status = 1 };
            db.AddRange(account, user, shop);
            var now = DateTimeOffset.UtcNow;
            Voucher Voucher(string code, Guid? storeId, int days) => new() { Code = code, StoreId = storeId, Status = "ACTIVE", DiscountType = "FIXED", DiscountValue = 10000, PerUserLimit = 10, StartsAt = now.AddDays(-1), ExpiresAt = now.AddDays(days) };
            // More shop rows than the page size, all ordered before the platform rows.
            var shopRows = Enumerable.Range(0, 9).Select(index => Voucher("SHOP" + index, shop.Id, 1)).ToArray();
            var platform = Enumerable.Range(0, 5).Select(index => Voucher("PLATFORM" + index, null, index + 2)).ToArray();
            platform[1].DiscountType = "SHIPPING";
            var owned = Voucher("PRIVATE", null, 1); owned.RewardOwnerUserId = user.Id;
            var expired = Voucher("EXPIRED", null, -1);
            db.AddRange(shopRows); db.AddRange(platform); db.AddRange(owned, expired);
            db.Add(new UserVoucher { UserId = user.Id, VoucherId = platform[0].Id, Status = "AVAILABLE", ClaimedAt = now });
            await db.SaveChangesAsync();
            var service = new MemberService(new CommerceStore(db));
            var ids = new List<Guid>();
            for (var page = 1; page <= 3; page++)
            {
                var result = await service.VouchersAsync(null, new(Page: page, PageSize: 2), default, "PLATFORM");
                Assert.Equal(5, result.TotalItems); Assert.Equal(3, result.TotalPages);
                Assert.All(result.Items, voucher => Assert.Null(voucher.StoreId));
                ids.AddRange(result.Items.Select(voucher => voucher.Id));
            }
            Assert.Equal(platform.Select(voucher => voucher.Id), ids);
            var emptyPage = await service.VouchersAsync(null, new(Page: 4, PageSize: 2), default, "PLATFORM");
            Assert.Empty(emptyPage.Items); Assert.Equal(5, emptyPage.TotalItems);
            var unclaimed = await service.VouchersAsync(user.Id, new(PageSize: 50, Status: "UNCLAIMED"), default, "PLATFORM");
            Assert.Equal(4, unclaimed.TotalItems); Assert.DoesNotContain(unclaimed.Items, voucher => voucher.Id == platform[0].Id || voucher.Id == owned.Id);
            var all = await service.VouchersAsync(null, new(PageSize: 50), default);
            Assert.Equal(14, all.TotalItems);
            var shopPage = await service.VouchersAsync(null, new(PageSize: 50, StoreId: shop.Id), default);
            Assert.Equal(9, shopPage.TotalItems); Assert.All(shopPage.Items, voucher => Assert.Equal(shop.Id, voucher.StoreId));
            var shopScope = await service.VouchersAsync(null, new(PageSize: 50), default, "SHOP");
            Assert.Equal(9, shopScope.TotalItems);
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("UNKNOWN")]
    public async Task RejectsInvalidScope(string scope)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=127.0.0.1;Port=55455;Database=unused;Username=postgres").Options;
        await using var db = new ApplicationDbContext(options);
        var error = await Assert.ThrowsAsync<BusinessException>(() => new MemberService(new CommerceStore(db)).VouchersAsync(null, new(), default, scope));
        Assert.Equal(400, error.StatusCode);
    }

    [Fact]
    public async Task RejectsPlatformScopeCombinedWithStoreId()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=127.0.0.1;Port=55455;Database=unused;Username=postgres").Options;
        await using var db = new ApplicationDbContext(options);
        var error = await Assert.ThrowsAsync<BusinessException>(() => new MemberService(new CommerceStore(db)).VouchersAsync(null, new(StoreId: Guid.NewGuid()), default, "PLATFORM"));
        Assert.Equal(400, error.StatusCode);
    }
}
