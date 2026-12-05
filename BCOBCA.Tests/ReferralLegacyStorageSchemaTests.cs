using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed class ReferralLegacyStorageSchemaTests
{
    [Fact]
    public void AutomaticParticipationNeedsNeitherEnrollmentTableNorJsonColumn()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=localhost;Database=model_only").Options);
        var property = db.Model.FindEntityType(typeof(ReferralPeriod))!.FindProperty("LegacyParticipantsJson");
        Assert.Null(property);
        Assert.DoesNotContain(db.Model.GetEntityTypes(), entity => entity.GetTableName() == "ReferralParticipants");
    }
}
