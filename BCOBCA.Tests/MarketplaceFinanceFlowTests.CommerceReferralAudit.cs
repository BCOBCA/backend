using BCOBCA.BLL.Services;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Common;
using System.Text.Json;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task CommerceReferralAuditDisputeHoldsQualificationAndRejectedRefundRestoresIt()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, _) = await ReferralProgram(db,f);
            await service.PublishAsync(f.Admin.Id,periodId,default);
            var period = await db.Set<ReferralPeriod>().SingleAsync();period.PublishedAt = period.StartsAt;
            var relation = new AffiliateReferral { ReferrerUserId = owner.Id,ReferredUserId = f.Buyer.Id,ReferralCode = owner.ReferralCode,Status = "PENDING",CreatedAt = period.StartsAt };
            db.Add(relation);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var data = await f.Add("AUDIT-REF-DISPUTE",8,"ONLINE");
            Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            var refund = new Refund { PaymentId = data.Payment.Id,Amount = 100000,Mode = "REFUND_ONLY",Status = "PENDING",Reason = "Late return under review",IdempotencyKey = "audit-ref-dispute" };
            db.Add(refund);await db.SaveChangesAsync();db.ChangeTracker.Clear();

            Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            Assert.Equal("HELD",await db.AffiliateReferrals.Select(r => r.Status).SingleAsync());
            Assert.Equal(0,(await service.MeAsync(owner.Id,null,default)).SuccessfulReferrals);
            Assert.False(await service.QualifyOneAsync(default));
            refund = await db.Refunds.SingleAsync();refund.Status = "REJECTED";refund.ClosedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            var restored = await db.AffiliateReferrals.SingleAsync();
            Assert.Equal("QUALIFIED",restored.Status);Assert.Equal(data.Order.Id,restored.QualifiedOrderId);
            Assert.Equal(1,(await service.MeAsync(owner.Id,null,default)).SuccessfulReferrals);
        });
    }

    [Fact]
    public async Task CommerceReferralAuditFullRefundReopensQualificationAndUsesNextSuccessfulOrder()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, _) = await ReferralProgram(db,f);await service.PublishAsync(f.Admin.Id,periodId,default);
            var period = await db.Set<ReferralPeriod>().SingleAsync();period.PublishedAt = period.StartsAt;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.Id,ReferredUserId = f.Buyer.Id,ReferralCode = owner.ReferralCode,Status = "PENDING",CreatedAt = period.StartsAt });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var first = await f.Add("AUDIT-REF-FIRST",9,"ONLINE");Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            var second = await f.Add("AUDIT-REF-NEXT",8,"ONLINE");
            var refund = new Refund { PaymentId = first.Payment.Id,Amount = 100000,Mode = "REFUND_ONLY",Status = "COMPLETED",Reason = "Approved exceptional full refund",IdempotencyKey = "audit-ref-full",CompletedAt = DateTimeOffset.UtcNow,ClosedAt = DateTimeOffset.UtcNow };
            db.AddRange(refund,new RefundLine { RefundId = refund.Id,OrderItemId = first.Item.Id,Quantity = first.Item.Quantity,Amount = first.Item.TotalPrice });
            (await db.Orders.SingleAsync(o => o.Id == first.Order.Id)).PaymentStatus = "REFUNDED";
            (await db.Payments.SingleAsync(p => p.Id == first.Payment.Id)).Status = "REFUNDED";
            await db.SaveChangesAsync();db.ChangeTracker.Clear();

            Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            Assert.Equal("PENDING",await db.AffiliateReferrals.Select(r => r.Status).SingleAsync());
            Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            var updated = await db.AffiliateReferrals.SingleAsync();
            Assert.Equal("QUALIFIED",updated.Status);Assert.Equal(second.Order.Id,updated.QualifiedOrderId);
            Assert.Single(await db.AuditLogs.Where(a => a.Action == "REFERRAL_QUALIFICATION_INVALIDATED").ToArrayAsync());
        });
    }

    [Fact]
    public async Task CommerceReferralAuditIssuanceChecksLateRefundBeforeWorkerAndPreservesIssuedVoucher()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, template) = await ReferralProgram(db,f);await service.PublishAsync(f.Admin.Id,periodId,default);
            var period = await db.Set<ReferralPeriod>().SingleAsync();period.PublishedAt = period.StartsAt;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.Id,ReferredUserId = f.Buyer.Id,ReferralCode = owner.ReferralCode,Status = "PENDING",CreatedAt = period.StartsAt });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var data = await f.Add("AUDIT-REF-ISSUE",8,"ONLINE");Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            period = await db.Set<ReferralPeriod>().SingleAsync();period.Status = "CLOSED";
            var achievedAt = await db.AffiliateReferrals.Select(r => r.QualifiedAt).SingleAsync();
            var result = new ReferralResult { PeriodId = periodId,UserId = owner.Id,Position = 1,SuccessfulReferrals = 1,AchievedAt = achievedAt!.Value,SnapshotJson = "{}" };
            var reward = JsonSerializer.Serialize(new ReferralRewardDto(template.Id,null,1000,1,30,1),new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var snapshot = JsonDocument.Parse(period.VoucherSnapshotsJson).RootElement.GetProperty(template.Id.ToString()).GetRawText();
            var pending = new ReferralRewardGrant { PeriodId = periodId,UserId = owner.Id,ResultId = result.Id,Type = "RANK",Status = "PENDING",ApprovedAt = DateTimeOffset.UtcNow,ApprovedByAccountId = f.Admin.Id,RewardJson = reward,VoucherSnapshotJson = snapshot };
            var issued = new ReferralRewardGrant { PeriodId = periodId,UserId = owner.Id,ResultId = result.Id,Type = "LEADERBOARD",Status = "ISSUED",IssuedAt = DateTimeOffset.UtcNow,RewardJson = "[]",VoucherSnapshotJson = "{}" };
            var voucher = new Voucher { Code = "AUDIT-REF-ISSUED",DiscountType = "FIXED",DiscountValue = 1000,Status = "ACTIVE",StartsAt = DateTimeOffset.UtcNow.AddDays(-1),ExpiresAt = DateTimeOffset.UtcNow.AddDays(10),ReferralRewardGrantId = issued.Id,RewardOwnerUserId = owner.Id };
            db.AddRange(result,pending,issued,voucher,new Refund { PaymentId = data.Payment.Id,Amount = 100000,Mode = "REFUND_ONLY",Status = "PENDING",Reason = "Late refund blocks issuance",IdempotencyKey = "audit-ref-issue" });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();

            Assert.True(await service.IssueOneAsync(default));db.ChangeTracker.Clear();
            Assert.Equal("REVIEW_REQUIRED",await db.Set<ReferralRewardGrant>().Where(g => g.Id == pending.Id).Select(g => g.Status).SingleAsync());
            Assert.Equal("ISSUED",await db.Set<ReferralRewardGrant>().Where(g => g.Id == issued.Id).Select(g => g.Status).SingleAsync());
            Assert.Equal("ACTIVE",await db.Vouchers.Where(v => v.Id == voucher.Id).Select(v => v.Status).SingleAsync());
            Assert.False(await service.IssueOneAsync(default));

            var refund = await db.Refunds.SingleAsync();refund.Status = "REJECTED";refund.ClosedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var preview = await service.AwardPreviewAsync(f.Admin.Id,periodId,default);
            await service.ApproveAwardsAsync(f.Admin.Id,new(periodId,preview.Revision,preview.GrantCount,preview.TotalValue),default);
            db.ChangeTracker.Clear();
            Assert.Equal("PENDING",await db.Set<ReferralRewardGrant>().Where(g => g.Id == pending.Id).Select(g => g.Status).SingleAsync());
            Assert.True(await service.IssueOneAsync(default));db.ChangeTracker.Clear();
            Assert.Equal("ISSUED",await db.Set<ReferralRewardGrant>().Where(g => g.Id == pending.Id).Select(g => g.Status).SingleAsync());
        });
    }

    [Theory]
    [InlineData(10000)]
    [InlineData(100000)]
    public async Task CommerceReferralAuditClosedResultsStayFrozenAndOnlyFullReturnNeedsCorrection(decimal amount)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, _) = await ReferralProgram(db,f);await service.PublishAsync(f.Admin.Id,periodId,default);
            var period = await db.Set<ReferralPeriod>().SingleAsync();period.PublishedAt = period.StartsAt;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.Id,ReferredUserId = f.Buyer.Id,ReferralCode = owner.ReferralCode,Status = "PENDING",CreatedAt = period.StartsAt });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var data = await f.Add("AUDIT-REF-CLOSED",8,"ONLINE",quantity: 10);Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            period = await db.Set<ReferralPeriod>().SingleAsync();period.Status = "CLOSED";
            var result = new ReferralResult { PeriodId = periodId,UserId = owner.Id,Position = 1,SuccessfulReferrals = 1,SnapshotJson = "{}" };
            var grant = new ReferralRewardGrant { PeriodId = periodId,UserId = owner.Id,ResultId = result.Id,Type = "RANK",RewardJson = "[]" };
            var refund = new Refund { PaymentId = data.Payment.Id,Amount = amount,Mode = "REFUND_ONLY",Status = "COMPLETED",Reason = "Exceptional refund after frozen result",IdempotencyKey = "audit-ref-closed",CompletedAt = DateTimeOffset.UtcNow,ClosedAt = DateTimeOffset.UtcNow };
            db.AddRange(result,grant,refund,new RefundLine { RefundId = refund.Id,OrderItemId = data.Item.Id,Quantity = (int)(amount / 10000),Amount = amount });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();

            Assert.True(await service.QualifyOneAsync(default));db.ChangeTracker.Clear();
            Assert.Equal(1,await db.Set<ReferralResult>().Select(r => r.SuccessfulReferrals).SingleAsync());
            Assert.Equal(amount == 100000 ? "PENDING" : "QUALIFIED",await db.AffiliateReferrals.Select(r => r.Status).SingleAsync());
            Assert.Equal(amount == 100000 ? "REVIEW_REQUIRED" : "AWAITING_APPROVAL",await db.Set<ReferralRewardGrant>().Select(g => g.Status).SingleAsync());
            if (amount < 100000) Assert.Equal(100000 - amount,await db.AffiliateReferrals.Select(r => r.QualifiedOrderAmount).SingleAsync());
        });
    }

    [Fact]
    public async Task CommerceReferralAuditClosingTargetsItsRevalidationBeforeUnrelatedBacklog()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, _) = await ReferralProgram(db,f);await service.PublishAsync(f.Admin.Id,periodId,default);
            var currentMonth = ReferralProgramRules.Month(DateTimeOffset.UtcNow);
            var currentRange = ReferralProgramRules.Range(currentMonth);
            var month = ReferralProgramRules.Month(currentRange.Start.AddDays(-1));var range = ReferralProgramRules.Range(month);
            var period = await db.Set<ReferralPeriod>().SingleAsync();period.Month = month;period.StartsAt = range.Start;period.EndsAt = range.End;period.PublishedAt = range.Start;
            var unrelated = new ReferralPeriod { Month = currentMonth,StartsAt = currentRange.Start,EndsAt = currentRange.End,Status = "PUBLISHED",ConfigurationJson = period.ConfigurationJson,VoucherSnapshotsJson = period.VoucherSnapshotsJson,PublishedAt = currentRange.Start };
            db.Add(unrelated);
            for (var index = 0;index < 101;index++)
            {
                var account = new Account { Email = $"referral-backlog-{index}@example.test",Status = 1 };
                var user = new User { AccountId = account.Id,ReferralCode = $"AUDITBACKLOG{index}" };
                var order = new Order { UserId = user.Id,OrderCode = $"AUDIT-BACKLOG-{index}",IdempotencyKey = $"audit-backlog-{index}",Status = "RETURNED",PaymentStatus = "REFUNDED",CreatedAt = range.Start.AddDays(-10) };
                db.AddRange(account,user,order,new AffiliateReferral { ReferrerUserId = owner.Id,ReferredUserId = user.Id,ReferralCode = owner.ReferralCode,Status = "QUALIFIED",QualifiedAt = range.Start.AddDays(-2),QualifiedPeriodId = unrelated.Id,QualifiedOrderId = order.Id,QualifiedOrderAmount = 100000,CreatedAt = order.CreatedAt });
            }
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var data = await f.Add("AUDIT-REF-CLOSE-TARGET",40,"ONLINE");
            var relation = new AffiliateReferral { ReferrerUserId = owner.Id,ReferredUserId = f.Buyer.Id,ReferralCode = owner.ReferralCode,Status = "HELD",ReviewReason = "Tự động tạm giữ lượt giới thiệu: đơn xét điều kiện đang xử lý hậu mãi.",QualifiedOrderId = data.Order.Id,QualifiedPeriodId = periodId,QualifiedOrderAmount = 100000,QualifiedAt = range.Start.AddDays(15),CreatedAt = range.Start };
            var manualAccount = new Account { Email = "referral-manual-hold@example.test",Status = 1 };
            var manualUser = new User { AccountId = manualAccount.Id,ReferralCode = "AUDITMANUALHOLD" };
            db.AddRange(relation,manualAccount,manualUser,new AffiliateReferral { ReferrerUserId = owner.Id,ReferredUserId = manualUser.Id,ReferralCode = owner.ReferralCode,Status = "HELD",ReviewReason = "Admin đang xác minh bằng chứng",QualifiedAt = range.Start.AddDays(2),QualifiedPeriodId = periodId,CreatedAt = range.Start });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();

            await service.CloseAsync(f.Admin.Id,periodId,default);db.ChangeTracker.Clear();
            Assert.Equal("CLOSED",await db.Set<ReferralPeriod>().Where(p => p.Id == periodId).Select(p => p.Status).SingleAsync());
            Assert.Equal("QUALIFIED",await db.AffiliateReferrals.Where(r => r.Id == relation.Id).Select(r => r.Status).SingleAsync());
            Assert.Equal(1,await db.Set<ReferralResult>().Where(r => r.PeriodId == periodId).Select(r => r.SuccessfulReferrals).SingleAsync());
            Assert.Equal(101,await db.AffiliateReferrals.CountAsync(r => r.QualifiedPeriodId == unrelated.Id && r.Status == "QUALIFIED"));
            Assert.Equal("HELD",await db.AffiliateReferrals.Where(r => r.ReferredUserId == manualUser.Id).Select(r => r.Status).SingleAsync());
        });
    }
}
