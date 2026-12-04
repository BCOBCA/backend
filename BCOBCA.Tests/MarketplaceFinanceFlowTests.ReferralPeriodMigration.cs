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
    public async Task ReferralPeriodMigrationPreservesLegacyAndRejectsLossOfNewAnnualRecords()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var (service, id, _, _) = await ReferralProgram(db, f); db.ChangeTracker.Clear();
            var original = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == id);
            var migrator = db.Database.GetService<IMigrator>();
            await migrator.MigrateAsync("20261204030736_BalanceAffiliateRefundAllocations");
            await migrator.MigrateAsync(); db.ChangeTracker.Clear();
            var restored = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == id);
            Assert.Equal("LEGACY_MONTHLY", restored.PeriodType); Assert.Equal(original.Month, restored.Month); Assert.Equal(original.ConfigurationJson, restored.ConfigurationJson);
            var annual = await service.CreatePeriodAsync(f.Admin.Id, DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Year.ToString(), default, "ANNUAL_RANK");
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync("20261204030736_BalanceAffiliateRefundAllocations"));
            Assert.Contains("Cannot downgrade", failure.ToString()); db.ChangeTracker.Clear();
            Assert.True(await db.Set<ReferralPeriod>().AnyAsync(p => p.Id == annual && p.PeriodType == "ANNUAL_RANK"));
            Assert.False(db.Database.HasPendingModelChanges());
        });
    }
}
