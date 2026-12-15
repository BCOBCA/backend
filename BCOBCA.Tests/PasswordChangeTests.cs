using System.Text.RegularExpressions;
using BCOBCA.BLL.Common;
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

public sealed class PasswordChangeTests
{
    private const string Old = "OldPassword123!", New = "NewPassword456!";
    private sealed class Mail : IAccountEmailSender
    {
        public int Count; public bool Fail = false; public string Body = "";
        public string Code => Regex.Match(Body, @"\b[0-9]{6}\b").Value;
        public void RequireConfiguration() { }
        public Task SendAsync(string recipient, string subject, string body, CancellationToken ct)
        { Count++; Body = body; if (Fail) throw new BusinessException("Unavailable", 503); return Task.CompletedTask; }
    }
    private static AccountSecurityService Service(ApplicationDbContext db, Mail mail) => new(new CommerceStore(db),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Jwt:SigningKey"] = "test-password-change-only-key-01234567890123456789" }).Build(), mail);
    private static async Task<Account> Account(ApplicationDbContext db)
    {
        var account = new Account { Email = "buyer@example.test", Status = 1 };
        account.PasswordHash = new PasswordHasher<Account>().HashPassword(account, Old);
        db.Accounts.Add(account);
        db.RefreshTokens.Add(new RefreshToken { AccountId = account.Id, TokenHash = new string('C',64), FamilyId = Guid.NewGuid(), ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) });
        await db.SaveChangesAsync(); return account;
    }

    [Fact]
    public async Task SavingSendsOtpWithoutChangingPasswordOrRevokingSession()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db); var hash = account.PasswordHash; var mail = new Mail();
            await Service(db, mail).ChangeAsync(account.Id, new(Old, New, New), default);
            Assert.Equal(hash, account.PasswordHash);
            Assert.Equal(1, mail.Count); Assert.Equal(6, mail.Code.Length);
            Assert.Null((await db.RefreshTokens.SingleAsync()).RevokedAt);
        });
    }

    [Theory]
    [InlineData("WrongPassword123!", New, New)]
    [InlineData(Old, "weak", "weak")]
    [InlineData(Old, New, "MismatchPassword123!")]
    [InlineData(Old, New, "")]
    public async Task InvalidCredentialsNeverSendEmailOrCreateChallenge(string old, string password, string confirm)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db); var hash = account.PasswordHash; var mail = new Mail();
            await Assert.ThrowsAsync<BusinessException>(() => Service(db,mail).ChangeAsync(account.Id,new(old,password,confirm),default));
            Assert.Equal(0,mail.Count); Assert.Equal(hash,account.PasswordHash); Assert.Empty(await db.AccountActionTokens.ToListAsync());
        });
    }

    [Fact]
    public async Task CorrectOtpCommitsOnceAndRevokesAllSessionsAndRecoveryGrants()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account = await Account(db); var mail = new Mail(); var service = Service(db,mail);
            db.AccountActionTokens.Add(new() { AccountId=account.Id, Action="RESET_PASSWORD_OTP", TokenHash=new string('A',64), ExpiresAt=DateTimeOffset.UtcNow.AddMinutes(10), CreatedAt=DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            var challenge = await service.ChangeAsync(account.Id,new(Old,New,New),default);
            Assert.Equal("b***@example.test",challenge.MaskedEmail);
            var row = await db.AccountActionTokens.SingleAsync(x=>x.Id==challenge.ChallengeId);
            Assert.DoesNotContain(mail.Code,row.TokenHash); Assert.DoesNotContain(New,mail.Body); Assert.DoesNotContain(Old,mail.Body);
            var input = new BCOBCA.BLL.DTOs.ConfirmPasswordChangeRequest(challenge.ChallengeId,mail.Code,Old,New,New);
            await service.ConfirmChangeAsync(account.Id,input,default);
            Assert.NotEqual(PasswordVerificationResult.Failed,new PasswordHasher<Account>().VerifyHashedPassword(account,account.PasswordHash,New));
            Assert.All(await db.RefreshTokens.ToListAsync(),x=>Assert.NotNull(x.RevokedAt));
            Assert.All(await db.AccountActionTokens.ToListAsync(),x=>Assert.NotNull(x.UsedAt));
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,input,default));
        });
    }

    [Fact]
    public async Task FiveWrongAttemptsLockOtpAndNeverChangePassword()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var account=await Account(db); var hash=account.PasswordHash; var mail=new Mail();var service=Service(db,mail);
            var challenge=await service.ChangeAsync(account.Id,new(Old,New,New),default);
            var correct=mail.Code; var wrong=correct=="000000"?"999999":"000000";
            for(var i=0;i<5;i++) await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,new(challenge.ChallengeId,wrong,Old,New,New),default));
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,new(challenge.ChallengeId,correct,Old,New,New),default));
            Assert.Equal(5,(await db.AccountActionTokens.SingleAsync()).FailedAttempts); Assert.Equal(hash,account.PasswordHash);
        });
    }

    [Fact]
    public async Task CooldownResendAndExpiryPreventOldCodeFromWorking()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options); var account=await Account(db);var mail=new Mail();var service=Service(db,mail);
            var first=await service.ChangeAsync(account.Id,new(Old,New,New),default);var firstCode=mail.Code;
            var error=await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(account.Id,new(Old,New,New),default)); Assert.Equal(429,error.StatusCode); Assert.Equal(1,mail.Count);
            var row=await db.AccountActionTokens.SingleAsync(); row.CreatedAt=DateTimeOffset.UtcNow.AddMinutes(-2); await db.SaveChangesAsync();
            var second=await service.ChangeAsync(account.Id,new(Old,New,New),default);
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,new(first.ChallengeId,firstCode,Old,New,New),default));
            row=await db.AccountActionTokens.SingleAsync(x=>x.Id==second.ChallengeId);row.ExpiresAt=DateTimeOffset.UtcNow.AddSeconds(-1); await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,new(second.ChallengeId,mail.Code,Old,New,New),default));
        });
    }

    [Fact]
    public async Task FailedDeliveryInvalidatesChallengeWithoutChangingPassword()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options); var account=await Account(db);var hash=account.PasswordHash;var mail=new Mail { Fail=true };var service=Service(db,mail);
            await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(account.Id,new(Old,New,New),default));
            var row=await db.AccountActionTokens.SingleAsync();Assert.NotNull(row.UsedAt); Assert.Equal(hash,account.PasswordHash);
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,new(row.Id,mail.Code,Old,New,New),default));
        });
    }

    [Fact]
    public async Task OtpIsBoundToAccountNewPasswordEmailAndCurrentPasswordHash()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var account=await Account(db);var mail=new Mail();var service=Service(db,mail);
            var other=new Account { Email="other@example.test",Status=1 };other.PasswordHash=new PasswordHasher<Account>().HashPassword(other,Old);db.Accounts.Add(other);await db.SaveChangesAsync();
            var challenge=await service.ChangeAsync(account.Id,new(Old,New,New),default);var code=mail.Code;
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(other.Id,new(challenge.ChallengeId,code,Old,New,New),default));
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,new(challenge.ChallengeId,code,Old,"ChangedPassword789!","ChangedPassword789!"),default));
            account.Email="changed@example.test";await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,new(challenge.ChallengeId,code,Old,New,New),default));
            account.Email="buyer@example.test";account.PasswordHash=new PasswordHasher<Account>().HashPassword(account,Old);await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(()=>service.ConfirmChangeAsync(account.Id,new(challenge.ChallengeId,code,Old,New,New),default));
        });
    }

    [Fact]
    public async Task MissingEmailAndUnavailableAccountNeverReceiveOtp()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var account=await Account(db);var mail=new Mail();var service=Service(db,mail);
            account.Email="";await db.SaveChangesAsync();await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(account.Id,new(Old,New,New),default));
            account.Email="buyer@example.test";account.Status=0;await db.SaveChangesAsync();await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(account.Id,new(Old,New,New),default));
            Assert.Equal(0,mail.Count);
        });
    }

    [Fact]
    public async Task ParallelConfirmationHasOnlyOneSuccessfulCommit()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var account=await Account(db);var mail=new Mail();
            var challenge=await Service(db,mail).ChangeAsync(account.Id,new(Old,New,New),default);var code=mail.Code;
            async Task<bool> Confirm() {
                await using var concurrent=new ApplicationDbContext(options);
                try { await Service(concurrent,new Mail()).ConfirmChangeAsync(account.Id,new(challenge.ChallengeId,code,Old,New,New),default);return true; }
                catch(Exception error) when(error is BusinessException || DatabaseConflicts.IsConcurrency(error)) { return false; }
            }
            var results=await Task.WhenAll(Confirm(),Confirm());Assert.Single(results,x=>x);
            await db.Entry(account).ReloadAsync();Assert.NotEqual(PasswordVerificationResult.Failed,new PasswordHasher<Account>().VerifyHashedPassword(account,account.PasswordHash,New));
        });
    }
}
