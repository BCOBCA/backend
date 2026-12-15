using System.Text.RegularExpressions;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class PasswordRecoveryTests
{
    private sealed class Mail : IAccountEmailSender
    {
        public string Body = "";
        public int Count;
        public bool Fail;
        public void RequireConfiguration() { }
        public Task SendAsync(string recipient, string subject, string body, CancellationToken ct)
        {
            if (Fail) throw new BusinessException("Mail unavailable", 503);
            Count++; Body = body; return Task.CompletedTask;
        }
        public string Code => Regex.Match(Body, @"\b[0-9]{6}\b").Value;
    }
    private static AccountSecurityService Service(ApplicationDbContext db, Mail mail) => new(new CommerceStore(db),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Jwt:SigningKey"] = "test-only-password-recovery-key-01234567890123456789", ["Auth:ActionTokenMinutes"] = "10"
        }).Build(), mail);
    private static async Task<Account> Account(ApplicationDbContext db)
    {
        var account = new Account { Email = "buyer@example.test", Status = 1 };
        account.PasswordHash = new PasswordHasher<Account>().HashPassword(account, "OldPassword123!");
        db.Accounts.Add(account); await db.SaveChangesAsync(); return account;
    }

    [Fact]
    public async Task CodeIsEmailedVerifiedThenUsedOnceToResetPasswordAndRevokeSessions()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db);
            db.RefreshTokens.Add(new RefreshToken { AccountId = account.Id, TokenHash = new string('A',64), FamilyId = Guid.NewGuid(), ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) });
            await db.SaveChangesAsync();
            var mail = new Mail(); var service = Service(db, mail);
            var challenge = await service.RequestResetCodeAsync(new("  BUYER@example.test  ", true), default);
            Assert.Equal(6, mail.Code.Length); Assert.Equal(1, mail.Count);
            var row = await db.AccountActionTokens.SingleAsync(); Assert.NotEqual(mail.Code, row.TokenHash);
            var grant = await service.VerifyResetCodeAsync(new("buyer@example.test", challenge.ChallengeId, mail.Code), default);
            await Assert.ThrowsAsync<BusinessException>(() => service.VerifyResetCodeAsync(new("buyer@example.test", challenge.ChallengeId, mail.Code), default));
            await Assert.ThrowsAsync<BusinessException>(() => service.ResetAsync(new(grant.ResetToken, "NewPassword456!"), default));
            await Assert.ThrowsAsync<BusinessException>(() => service.CompleteResetAsync(new(grant.ResetToken, "NewPassword456!", "DifferentPassword789!"), default));
            await service.CompleteResetAsync(new(grant.ResetToken, "NewPassword456!", "NewPassword456!"), default);
            Assert.NotEqual(PasswordVerificationResult.Failed, new PasswordHasher<Account>().VerifyHashedPassword(account, account.PasswordHash, "NewPassword456!"));
            Assert.All(await db.RefreshTokens.ToListAsync(), token => Assert.NotNull(token.RevokedAt));
            await Assert.ThrowsAsync<BusinessException>(() => service.CompleteResetAsync(new(grant.ResetToken, "OtherPassword789!", "OtherPassword789!"), default));
        });
    }

    [Fact]
    public async Task UnknownBlockedDeletedAndInvalidEmailCannotReceiveCode()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db); var mail = new Mail(); var service = Service(db, mail);
            foreach (var email in new[] { "missing@example.test", "not-an-email", "" })
                await Assert.ThrowsAsync<BusinessException>(() => service.RequestResetCodeAsync(new(email,true), default));
            account.Status = 0; await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(() => service.RequestResetCodeAsync(new(account.Email,true), default));
            account.Status = 1; account.IsDeleted = true; await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(() => service.RequestResetCodeAsync(new(account.Email,true), default));
            Assert.Equal(0, mail.Count); Assert.Empty(await db.AccountActionTokens.ToListAsync());
        });
    }

    [Fact]
    public async Task FiveWrongAttemptsLockCodeAndExpiryAndEmailMismatchAreRejected()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db); var mail = new Mail(); var service = Service(db, mail);
            var challenge = await service.RequestResetCodeAsync(new(account.Email,true), default);
            await Assert.ThrowsAsync<BusinessException>(() => service.VerifyResetCodeAsync(new("other@example.test", challenge.ChallengeId, mail.Code), default));
            var wrong = mail.Code == "000000" ? "999999" : "000000";
            for (var i=0; i<5; i++) await Assert.ThrowsAsync<BusinessException>(() => service.VerifyResetCodeAsync(new(account.Email, challenge.ChallengeId, wrong), default));
            await Assert.ThrowsAsync<BusinessException>(() => service.VerifyResetCodeAsync(new(account.Email, challenge.ChallengeId, mail.Code), default));
            Assert.Equal(5, (await db.AccountActionTokens.SingleAsync()).FailedAttempts);
            var row = await db.AccountActionTokens.SingleAsync(); row.CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-2); await db.SaveChangesAsync();
            challenge = await service.RequestResetCodeAsync(new(account.Email,true), default);
            row = await db.AccountActionTokens.SingleAsync(t => t.Id == challenge.ChallengeId); row.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1); await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(() => service.VerifyResetCodeAsync(new(account.Email, challenge.ChallengeId, mail.Code), default));
        });
    }

    [Fact]
    public async Task ResendHasCooldownAndInvalidatesPreviousCodeAndGrant()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db); var mail = new Mail(); var service = Service(db, mail);
            var first = await service.RequestResetCodeAsync(new(account.Email,true), default); var oldCode = mail.Code;
            var cooldown = await Assert.ThrowsAsync<BusinessException>(() => service.RequestResetCodeAsync(new(account.Email,true), default)); Assert.Equal(429,cooldown.StatusCode);
            var grant = await service.VerifyResetCodeAsync(new(account.Email,first.ChallengeId,oldCode),default);
            (await db.AccountActionTokens.SingleAsync(t => t.Id == first.ChallengeId)).CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-2); await db.SaveChangesAsync();
            await service.RequestResetCodeAsync(new(account.Email,true),default);
            await Assert.ThrowsAsync<BusinessException>(() => service.CompleteResetAsync(new(grant.ResetToken,"NewPassword456!","NewPassword456!"),default));
            Assert.Equal(2,mail.Count);
        });
    }

    [Fact]
    public async Task FailedMailNeverProducesUsableChallengeAndCanBeRetried()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db); var mail = new Mail { Fail = true }; var service = Service(db,mail);
            await Assert.ThrowsAsync<BusinessException>(() => service.RequestResetCodeAsync(new(account.Email,true),default));
            Assert.All(await db.AccountActionTokens.ToListAsync(), row => Assert.NotNull(row.UsedAt));
            mail.Fail = false; await service.RequestResetCodeAsync(new(account.Email,true),default); Assert.Equal(1,mail.Count);
        });
    }

    [Fact]
    public async Task ResentCodeReplacesAnUnusedCodeAndAnExpiredGrantCannotResetPassword()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db); var mail = new Mail(); var service = Service(db,mail);
            var first = await service.RequestResetCodeAsync(new(account.Email,true),default); var oldCode = mail.Code;
            (await db.AccountActionTokens.SingleAsync()).CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-2); await db.SaveChangesAsync();
            var second = await service.RequestResetCodeAsync(new(account.Email,true),default);
            await Assert.ThrowsAsync<BusinessException>(() => service.VerifyResetCodeAsync(new(account.Email,first.ChallengeId,oldCode),default));
            var grant = await service.VerifyResetCodeAsync(new(account.Email,second.ChallengeId,mail.Code),default);
            var row = await db.AccountActionTokens.SingleAsync(x => x.Action == "RESET_PASSWORD_OTP"); row.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1); await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(() => service.CompleteResetAsync(new(grant.ResetToken,"NewPassword456!","NewPassword456!"),default));
            Assert.NotEqual(PasswordVerificationResult.Failed,new PasswordHasher<Account>().VerifyHashedPassword(account,account.PasswordHash,"OldPassword123!"));
        });
    }

    [Fact]
    public async Task ConcurrentCodeVerificationIssuesAtMostOneGrant()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var setup = new ApplicationDbContext(options); var account = await Account(setup); var mail = new Mail();
            var challenge = await Service(setup,mail).RequestResetCodeAsync(new(account.Email,true),default);
            async Task<Exception?> Verify()
            {
                await using var db = new ApplicationDbContext(options);
                return await Record.ExceptionAsync(() => Service(db,mail).VerifyResetCodeAsync(new(account.Email,challenge.ChallengeId,mail.Code),default));
            }
            var results = await Task.WhenAll(Verify(),Verify());
            Assert.Single(results,error => error is null); Assert.Single(results,error => error is not null);
            Assert.Equal(1,await setup.AccountActionTokens.CountAsync(row => row.Action == "RESET_PASSWORD_OTP"));
        });
    }
}
