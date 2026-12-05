using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    private sealed record RetiredEnrollmentEvidence(Guid Id, Guid PeriodId, Guid UserId, DateTimeOffset JoinedAt);

    [Fact]
    public async Task EnrollmentTableRetirementGuardsUnexpectedRowsAndPreservesAutomaticFlows()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var (service, legacyId, owner, _) = await ReferralProgram(db, f);
            await service.PublishAsync(f.Admin.Id, legacyId, default);
            var migrator = db.Database.GetService<IMigrator>();
            async Task<bool> TableExists() => await db.Database.SqlQueryRaw<bool>(
                """SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema='public' AND table_name='ReferralParticipants') AS "Value" """).SingleAsync();
            Assert.False(await TableExists());

            // A downgrade restores the original empty schema, never a new JSON enrollment column.
            await migrator.MigrateAsync("20261205110000_RequireReferralAwardApproval");
            Assert.True(await TableExists());
            var entryId = Guid.NewGuid(); var joinedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""INSERT INTO "ReferralParticipants" ("Id","PeriodId","UserId","JoinedAt") VALUES ({entryId},{legacyId},{owner.Id},{joinedAt})""");
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync());
            Assert.Contains("unexpected enrollment data exists", failure.ToString());
            Assert.True(await TableExists());
            var retained = await db.Database.SqlQuery<RetiredEnrollmentEvidence>(
                $"""SELECT "Id","PeriodId","UserId","JoinedAt" FROM "ReferralParticipants" WHERE "Id"={entryId}""").SingleAsync();
            Assert.Equal(new(entryId, legacyId, owner.Id, joinedAt), retained);
            Assert.DoesNotContain("20261205120000_DropLegacyReferralParticipants", await db.Database.GetAppliedMigrationsAsync());

            // Remove only this synthetic scratch-database row to exercise the authorized empty-table path.
            await db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "ReferralParticipants" WHERE "Id"={entryId}""");
            await migrator.MigrateAsync(); db.ChangeTracker.Clear();
            Assert.False(await TableExists());
            Assert.False(db.Database.HasPendingModelChanges());
            await service.ParticipateAsync(owner.Id, null, default);
            await service.ParticipateAsync(owner.Id, null, default);
            await service.ParticipateAsync(f.Buyer.Id, null, default);
            Assert.True((await service.MeAsync(f.Buyer.Id, null, default)).IsParticipating);
            Assert.Equal(0, (await service.ProgramAsync(null, default)).ParticipantCount);
            var now = DateTimeOffset.UtcNow;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.ReferralCode, Status = "QUALIFIED", QualifiedAt = now, QualifiedPeriodId = legacyId, CreatedAt = now });
            await db.SaveChangesAsync();
            Assert.Equal(owner.Id, Assert.Single((await service.LeaderboardAsync(owner.Id, null, new(), default)).Items).UserId);
            Assert.Equal(1, (await service.ProgramAsync(null, default)).ParticipantCount);

            var (_, annualId, template) = await NewReferralYearAsync(db, f);
            await NewReferralTopMonthAsync(service, f, template);
            var invited = await AddProductAffiliate(db, "AUTOMATIC-NEW-FLOW");
            db.Add(new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = invited.User.Id, ReferralCode = owner.ReferralCode, Status = "QUALIFIED", QualifiedAt = now, QualifiedPeriodId = annualId, CreatedAt = now });
            await db.SaveChangesAsync();
            Assert.Equal(1, (await service.MeAsync(owner.Id, null, default, ReferralProgramRules.AnnualRank)).SuccessfulReferrals);
            Assert.Equal(owner.Id, Assert.Single((await service.LeaderboardAsync(owner.Id, null, new(), default, ReferralProgramRules.MonthlyTop)).Items).UserId);
            Assert.Equal(owner.Id, Assert.Single((await service.ManagementLeaderboardAsync(f.Admin.Id, new(), default)).Items).UserId);
            Assert.False(await TableExists());

            // Repeated down/up remains safe when the retired table is empty.
            await migrator.MigrateAsync("20261205110000_RequireReferralAwardApproval");
            Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""SELECT COUNT(*)::integer AS "Value" FROM "ReferralParticipants" """).SingleAsync());
            await migrator.MigrateAsync();
            Assert.False(await TableExists());
        });
    }
}
