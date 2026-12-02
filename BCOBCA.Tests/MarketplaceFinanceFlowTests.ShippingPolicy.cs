using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task VoucherOnlyShippingMigrationDisablesLegacyFlagWithoutRepricingExistingOrders()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var existing=await f.Add("HISTORICAL-FREE-SHIPPING",0);
            var order=await db.Orders.SingleAsync();order.ShippingFee=42900;order.ShippingDiscountAmount=42900;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var applied=(await db.Database.GetAppliedMigrationsAsync()).ToArray();
            var position=Array.FindIndex(applied,id=>id.EndsWith("_VoucherOnlyShippingSupport",StringComparison.Ordinal));
            Assert.True(position>0);
            var migrator=db.GetService<IMigrator>();
            await migrator.MigrateAsync(applied[position-1]);
            Assert.True((await db.Set<MarketplaceFinanceConfiguration>().AsNoTracking().SingleAsync()).SponsorStandardShipping);
            await migrator.MigrateAsync();db.ChangeTracker.Clear();
            Assert.False((await db.Set<MarketplaceFinanceConfiguration>().AsNoTracking().SingleAsync()).SponsorStandardShipping);
            order=await db.Orders.AsNoTracking().SingleAsync();
            Assert.Equal(existing.Order.Id,order.Id);Assert.Equal(100000,order.TotalAmount);Assert.Equal(42900,order.ShippingDiscountAmount);
            Assert.Equal(100000,(await db.Payments.AsNoTracking().SingleAsync()).Amount);
            Assert.False(db.Database.HasPendingModelChanges());
        });
    }

    [Fact]
    public async Task ShippingSupportIsVoucherOnlyAndLegacySettingsCannotEnableUnconditionalSponsorship()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            Assert.False((await db.Set<MarketplaceFinanceConfiguration>().SingleAsync()).SponsorStandardShipping);
            await db.Set<MarketplaceFinanceConfiguration>().ExecuteUpdateAsync(s=>s.SetProperty(c=>c.SponsorStandardShipping,true));db.ChangeTracker.Clear();
            var settings=await f.Ledger.SettingsAsync(default);
            Assert.False(settings.SponsorStandardShipping);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ConfigureAsync(f.Admin.Id,new(settings.ShopResponseHours,settings.MinimumWithdrawal,settings.MaximumWithdrawal,settings.Revision,true),default));
            db.ChangeTracker.Clear();
            var saved=await f.Ledger.ConfigureAsync(f.Admin.Id,new(settings.ShopResponseHours,settings.MinimumWithdrawal,settings.MaximumWithdrawal,settings.Revision),default);
            Assert.False(saved.SponsorStandardShipping);Assert.False((await db.Set<MarketplaceFinanceConfiguration>().AsNoTracking().SingleAsync()).SponsorStandardShipping);
        });
    }
}
