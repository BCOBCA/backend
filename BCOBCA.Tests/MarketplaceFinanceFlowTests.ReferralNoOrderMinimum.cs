using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task LowValueReferralIgnoresObsoleteOrderMinimumButStillWaitsSevenDays()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var (service, yearId, _) = await NewReferralYearAsync(db, f, 999999);
            var owner = await AddProductAffiliate(db, "NO-ORDER-MINIMUM");
            var period = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId);
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var config = JsonSerializer.Deserialize<ReferralConfigurationDto>(period.ConfigurationJson, json)!;
            period.ConfigurationJson = JsonSerializer.Serialize(config with { MinOrderAmount = 999999 }, json);
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, Status = "PENDING", CreatedAt = DateTimeOffset.UtcNow.AddDays(-15) });
            await db.SaveChangesAsync();
            await f.Add("NO-MIN-WAIT", days: 6, earnings: false);
            Assert.False(await service.QualifyOneAsync(default));
            var delivered = await f.Add("NO-MIN-VALID", days: 8, earnings: false);
            var item = await db.OrderItems.SingleAsync(i => i.Id == delivered.Item.Id); item.TotalPrice = 1;
            (await db.Orders.SingleAsync(o => o.Id == delivered.Order.Id)).TotalAmount = 1;
            (await db.Payments.SingleAsync(p => p.Id == delivered.Payment.Id)).Amount = 1;
            (await db.Shipments.SingleAsync(s => s.Id == delivered.Shipment.Id)).CollectedCodAmount = 1;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.True(await service.QualifyOneAsync(default)); Assert.False(await service.QualifyOneAsync(default));
            var referral = await db.AffiliateReferrals.SingleAsync(); Assert.Equal(delivered.Order.Id, referral.QualifiedOrderId);
            Assert.Equal(yearId, referral.QualifiedPeriodId);
            Assert.Equal(0, (await service.ProgramAsync(null, default, "ANNUAL_RANK")).MinOrderAmount);
            Assert.Equal(1, (await service.MeAsync(owner.User.Id, null, default, "ANNUAL_RANK")).SuccessfulReferrals);
        });
    }
}
