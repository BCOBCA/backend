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
    public async Task RegistrationEvidenceUsesServerAddressAndNeverAcceptsForwardedOrBodyAddress()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var owner = await AddProductAffiliate(db, "REGISTRATION-EVIDENCE");
            var auth = new AuthService(f.Repo, f.Config, new BCOBCA.BLL.Validators.RegisterValidator(), new BCOBCA.BLL.Validators.LoginValidator(), new BCOBCA.BLL.Validators.ProfileValidator());
            var context = new Microsoft.AspNetCore.Http.DefaultHttpContext(); context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.0.2.3"); context.Request.Headers["X-Forwarded-For"] = "203.0.113.99";
            var controller = new BCOBCA.API.Controllers.AuthController(auth, null!, f.Config) { ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = context } };
            var request = new RegisterRequest("registration-evidence@example.test", "StrongPassword123", "Registration evidence", ReferralCode: owner.User.ReferralCode, RegistrationDeviceId: " app-installation ", RegistrationPlatform: "web", RegistrationOs: "Windows") { RegistrationIpAddress = "203.0.113.88" };
            await controller.Register(request, default);
            var evidence = await db.AffiliateReferrals.AsNoTracking().SingleAsync(); Assert.Equal("192.0.2.3", evidence.RegistrationIpAddress); Assert.Equal("app-installation", evidence.RegistrationDeviceId); Assert.Equal("Windows", evidence.RegistrationOs);
            var registered = await db.Users.AsNoTracking().SingleAsync(u => u.Id == evidence.ReferredUserId);
            Assert.Equal("app-installation", registered.RegistrationDeviceId); Assert.Equal("192.0.2.3", registered.RegistrationIpAddress);
            await controller.Register(new("registration-without-referral@example.test", "StrongPassword123", "No referral", RegistrationDeviceId: "separate-installation"), default);
            var separate = await db.Users.AsNoTracking().SingleAsync(u => u.FullName == "No referral");
            Assert.Equal("separate-installation", separate.RegistrationDeviceId); Assert.Equal("192.0.2.3", separate.RegistrationIpAddress);
            var publicEntity = System.Text.Json.JsonSerializer.Serialize(separate, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            Assert.DoesNotContain("registrationDeviceId", publicEntity); Assert.DoesNotContain("192.0.2.3", publicEntity);
            var json = "{\"email\":\"user@example.test\",\"password\":\"StrongPassword123\",\"fullName\":\"User\",\"registrationIpAddress\":\"203.0.113.1\"}";
            var parsed = System.Text.Json.JsonSerializer.Deserialize<RegisterRequest>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)); Assert.Null(parsed!.RegistrationIpAddress);
        });
    }
    [Fact]
    public async Task ManagementCountsScopeRankPagingAndEvidenceAccessAreConsistent()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var (service, yearId, template) = await NewReferralYearAsync(db, f); var monthId = await NewReferralTopMonthAsync(service, f, template);
            var owner = await AddProductAffiliate(db, "MANAGEMENT-OWNER"); var second = await AddProductAffiliate(db, "MANAGEMENT-SECOND");
            var now = DateTimeOffset.UtcNow; var year = int.Parse(ReferralProgramRules.Year(now)); var previous = ReferralProgramRules.Range((year - 1).ToString(), ReferralProgramRules.AnnualRank);
            var referral = new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", CreatedAt = now, QualifiedAt = now, QualifiedPeriodId = yearId, RegistrationDeviceId = "installation-1", RegistrationIpAddress = "192.0.2.10", RegistrationPlatform = "web" };
            var more = await AddProductAffiliate(db, "MANAGEMENT-INVITED");
            db.AddRange(referral, new AffiliateReferral { ReferrerUserId = second.User.Id, ReferredUserId = more.User.Id, ReferralCode = second.User.ReferralCode, Status = "QUALIFIED", CreatedAt = previous.Start.AddDays(20), QualifiedAt = now.AddMinutes(-1), QualifiedPeriodId = yearId });
            var yearly = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId); yearly.PolicyVersion = 7;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var overview = await service.ManagementOverviewAsync(f.Admin.Id, year, default);
            Assert.Equal(1, overview.Metrics.Single(m => m.Key == "total").Value); Assert.Equal(1, overview.Metrics.Single(m => m.Key == "qualified").Value); Assert.Equal(12, overview.Months.Count); Assert.Equal(1, overview.Months.Sum(m => m.Total)); Assert.Empty(overview.Activities);
            var monthly = await service.ManagementLeaderboardAsync(f.Admin.Id, new(Page: 1, PageSize: 1, Search: "MANAGEMENT-OWNER"), default); Assert.Single(monthly.Items); Assert.Equal(2, monthly.Items[0].Position);
            var annual = await service.ManagementLeaderboardAsync(f.Admin.Id, new(PeriodType: "ANNUAL_RANK", Rank: 1), default); Assert.Single(annual.Items); Assert.Equal(second.User.Id, annual.Items[0].UserId); Assert.Equal(7, annual.Items[0].PolicyVersion);
            var unranked = await service.ManagementLeaderboardAsync(f.Admin.Id, new(PeriodType: "ANNUAL_RANK", Rank: 0), default); Assert.Single(unranked.Items); Assert.Equal(owner.User.Id, unranked.Items[0].UserId);
            var invited = await service.ManagementInvitedAsync(f.Admin.Id, owner.User.Id, new(Status: "QUALIFIED", Search: "FINANCE7"), default);
            // Search accepts name or account ID; no accidental fallback to another user.
            Assert.Empty(invited.Items);
            var detail = await service.ManagementReferralAsync(f.Admin.Id, referral.Id, default); Assert.Null(detail.Registration.DeviceId); Assert.Null(detail.Registration.IpAddress); Assert.False(detail.Registration.CanViewSensitiveEvidence);
            var admin = await db.Accounts.SingleAsync(a => a.Id == f.Admin.Id); admin.Role = "SuperAdmin"; await db.SaveChangesAsync();
            detail = await service.ManagementReferralAsync(f.Admin.Id, referral.Id, default); Assert.Equal("installation-1", detail.Registration.DeviceId); Assert.Equal("192.0.2.10", detail.Registration.IpAddress); Assert.True(detail.Registration.CanViewSensitiveEvidence); Assert.Single(await db.Set<AuditLog>().Where(a => a.Action == "READ_REFERRAL_REGISTRATION_DETAIL").ToArrayAsync());
            var all = await service.ManagementInvitedAsync(f.Admin.Id, owner.User.Id, new(Status: "QUALIFIED"), default); Assert.Single(all.Items); Assert.Equal("installation-1", all.Items[0].DeviceId);
            var full = await service.ManagementReferrerAsync(f.Admin.Id, owner.User.Id, null, year, default); Assert.Equal(1, full.Stats.Qualified); Assert.Equal(2, full.MonthlyPosition); Assert.Equal(0, full.Rank);
            var grants = await service.ManagementGrantsAsync(f.Admin.Id, new(), default); Assert.Empty(grants.Items); Assert.Equal(0, grants.Summary.TotalValue);
            var pendingOwner = await AddProductAffiliate(db, "PENDING-ONLY-OWNER"); var pendingUser = await AddProductAffiliate(db, "PENDING-ONLY-INVITED");
            db.Add(new AffiliateReferral { ReferrerUserId = pendingOwner.User.Id, ReferredUserId = pendingUser.User.Id, ReferralCode = pendingOwner.User.ReferralCode, Status = "PENDING", CreatedAt = now }); await db.SaveChangesAsync();
            var pendingRows = await service.ManagementLeaderboardAsync(f.Admin.Id, new(Search: "PENDING-ONLY-OWNER"), default); Assert.Single(pendingRows.Items); Assert.Equal(0, pendingRows.Items[0].SuccessfulReferrals); Assert.Equal(1, pendingRows.Items[0].PendingReferrals); Assert.Null(pendingRows.Items[0].Position);
            var topRows = await service.ManagementLeaderboardAsync(f.Admin.Id, new(Search: "PENDING-ONLY-OWNER", TopOnly: true), default); Assert.Empty(topRows.Items);
            var forbidden = await Assert.ThrowsAsync<BusinessException>(() => service.ManagementReferralAsync(f.BuyerAccount.Id, referral.Id, default)); Assert.Equal(403, forbidden.StatusCode);
            var entry = annual.Items[0]; var snapshot = new ReferralEntryDto(entry.UserId, entry.DisplayName, entry.AvatarUrl, 17, 9, 4, "Frozen rank", "medal", "#D32630", null, null, []);
            db.Add(new ReferralResult { PeriodId = yearId, UserId = entry.UserId, Position = 17, SuccessfulReferrals = 9, AchievedAt = now, SnapshotJson = System.Text.Json.JsonSerializer.Serialize(snapshot, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) });
            yearly = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId); yearly.Status = "CLOSED"; await db.SaveChangesAsync();
            var history = await service.ManagementLeaderboardAsync(f.Admin.Id, new(PeriodType: "ANNUAL_RANK", Rank: 4), default); Assert.Single(history.Items); Assert.Equal(17, history.Items[0].Position); Assert.Equal("Frozen rank", history.Items[0].RankName); Assert.Equal(9, history.Items[0].SuccessfulReferrals);
            var result = await db.Set<ReferralResult>().SingleAsync(r => r.PeriodId == yearId);
            var reward = new ReferralRewardDto(template.Id, "Frozen reward", 1000, 2, 30, 1);
            db.Add(new ReferralRewardGrant { PeriodId = yearId, ResultId = result.Id, UserId = entry.UserId, VoucherTemplateId = template.Id, Type = "ANNUAL_RANK", Status = "ISSUED", IssuedAt = now, RewardJson = System.Text.Json.JsonSerializer.Serialize(new[] { reward }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) });
            await db.SaveChangesAsync();
            var issued = await service.ManagementGrantsAsync(f.Admin.Id, new(PeriodType: "ANNUAL_RANK", Month: year.ToString(), Status: "ISSUED", Search: "MANAGEMENT-SECOND"), default);
            Assert.Single(issued.Items); Assert.Equal(7, issued.Items[0].PolicyVersion); Assert.Equal(2000, issued.Summary.TotalValue); Assert.Equal(1, issued.Summary.Issued);
            var hidden = await service.ManagementGrantsAsync(f.Admin.Id, new(PeriodType: "ANNUAL_RANK", Status: "FAILED"), default);
            Assert.Empty(hidden.Items); Assert.Equal(0, hidden.Summary.Eligible);
            var rewards = await service.ManagementUserRewardsAsync(f.Admin.Id, entry.UserId, new(), default);
            Assert.Single(rewards.Items); Assert.Equal(7, rewards.Items[0].PolicyVersion); Assert.Equal(2000, rewards.Items[0].TotalValue);
            foreach (var pair in new[] { (User: owner.User, Status: "PENDING"), (User: pendingOwner.User, Status: "FAILED") })
            {
                var extraResult = new ReferralResult { PeriodId = yearId, UserId = pair.User.Id, Position = pair.Status == "PENDING" ? 18 : 19, SuccessfulReferrals = 1, AchievedAt = now, SnapshotJson = System.Text.Json.JsonSerializer.Serialize(snapshot with { UserId = pair.User.Id }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) };
                db.AddRange(extraResult, new ReferralRewardGrant { PeriodId = yearId, ResultId = extraResult.Id, UserId = pair.User.Id, VoucherTemplateId = template.Id, Type = "ANNUAL_RANK", Status = pair.Status, RewardJson = System.Text.Json.JsonSerializer.Serialize(new[] { reward }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) });
            }
            await db.SaveChangesAsync();
            var totals = await service.ManagementGrantsAsync(f.Admin.Id, new(PeriodType: "ANNUAL_RANK"), default);
            Assert.Equal(3, totals.Summary.Eligible); Assert.Equal(1, totals.Summary.Pending); Assert.Equal(1, totals.Summary.Failed); Assert.Equal(2000, totals.Summary.TotalValue);
        });
    }
}
