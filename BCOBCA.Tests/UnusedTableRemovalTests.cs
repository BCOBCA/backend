using BCOBCA.DAL.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace BCOBCA.Tests;

public sealed class UnusedTableRemovalTests
{
    private static readonly string[] Removed = ["BrandCategories", "BrandCategoryMappings", "PointExpirations"];

    [Fact]
    public void ModelExcludesUnusedTablesAndPreservesCategoriesPointsAndWallets()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);
        var tables = db.Model.GetEntityTypes().Select(e => e.GetTableName()).ToArray();
        foreach (var name in Removed) Assert.DoesNotContain(name, tables);
        foreach (var name in new[] { "Categories", "Brands", "PointTransactions", "UserMemberships", "UserWallets", "AffiliateWallets" }) Assert.Contains(name, tables);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task MigrationDropsOnlyUnusedTablesAndCanRecreateTheirSchema()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            async Task<string[]> Tables()
                => await db.Database.SqlQueryRaw<string>("SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public'").ToArrayAsync();
            var original = await Tables();
            foreach (var name in Removed) Assert.DoesNotContain(name, original);
            var migrations = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            var removal = Assert.Single(migrations, m => m.EndsWith("_RemoveUnusedBrandCategoriesAndPointExpirations"));
            var assembly = db.GetService<IMigrationsAssembly>();
            var migration = assembly.CreateMigration(assembly.Migrations[removal], db.Database.ProviderName!);
            Assert.Equal(Removed.Order(), migration.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.DropTableOperation>().Select(o => o.Name).Order());
            Assert.Equal(3, migration.UpOperations.Count);
            var previous = migrations[Array.IndexOf(migrations, removal) - 1];
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(previous);
            var recreated = await Tables();
            Assert.Equal(Removed.Order(), recreated.Except(original).Order());
            await migrator.MigrateAsync();
            var current = await Tables();
            Assert.Equal(original.Order(), current.Order());
            foreach (var name in Removed) Assert.DoesNotContain(name, current);
            foreach (var name in new[] { "Categories", "Brands", "PointTransactions", "UserMemberships", "UserWallets", "AffiliateWallets" }) Assert.Contains(name, current);
        });
    }
}
