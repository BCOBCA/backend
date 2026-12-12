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
    public async Task OrderFlowMigrationPreservesOrdersSchedulesTrackingAndProtectsBankHistory()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("FLOW-MIGRATION",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var migrator = db.Database.GetService<IMigrator>();
            await migrator.MigrateAsync("20261212083255_HardenWalletReturns");
            await migrator.MigrateAsync();db.ChangeTracker.Clear();
            Assert.NotNull(await db.Shipments.Where(s => s.Id == data.Shipment.Id).Select(s => s.NextStatusCheckAt).SingleAsync());
            Assert.Equal(data.Order.OrderCode,await db.Orders.Where(o => o.Id == data.Order.Id).Select(o => o.OrderCode).SingleAsync());
            var source = new OnlineBankReceipt { PaymentId=data.Payment.Id,UserId=f.Buyer.Id,CheckoutGroupId=data.Order.Id,Amount=30000,BankReference="MIGRATION-BANK-REF",BankOccurredAt=DateTimeOffset.UtcNow,PostedAt=DateTimeOffset.UtcNow };
            db.Add(source);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var error = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync("20261212083255_HardenWalletReturns"));
            Assert.Contains("Cannot discard verified bank history",error.ToString());
            Assert.Equal(30000m,await db.Set<OnlineBankReceipt>().Where(r => r.Id == source.Id).Select(r => r.Amount).SingleAsync());
            Assert.Contains("20261212095432_OrderFlowBankReceiptsAndPolling",await db.Database.GetAppliedMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
        });
    }
}
