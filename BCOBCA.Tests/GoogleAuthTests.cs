using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.BLL.Validators;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class GoogleAuthTests
{
    private const string Password = "TestOnlyPassword123!";
    private sealed class Verifier : IGoogleIdentityVerifier
    {
        public GoogleIdentity Identity = new("google-subject", "google@example.test", "Google Buyer", "");
        public Task<GoogleIdentity> VerifyAsync(string token, CancellationToken ct)
            => token == "valid-google-token" ? Task.FromResult(Identity) : throw new BusinessException("Invalid Google token", 401);
    }
    private static AuthService Service(ApplicationDbContext db, Verifier verifier) => new(new CommerceStore(db),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Jwt:Issuer"] = "google-auth-tests", ["Jwt:Audience"] = "google-auth-tests",
            ["Jwt:SigningKey"] = "test-only-google-auth-signing-key-012345678901234567890123456789",
            ["Jwt:AccessTokenMinutes"] = "15", ["Jwt:RefreshTokenDays"] = "30"
        }).Build(), new RegisterValidator(), new LoginValidator(), new ProfileValidator(), verifier);

    private sealed class BeforeTransactionStore(ICommerceStore inner, Func<Task> beforeTransaction) : ICommerceStore
    {
        public bool HasTransaction => inner.HasTransaction;
        public DbSet<T> Set<T>() where T : class => inner.Set<T>();
        public Task ReloadAsync<T>(T entity, CancellationToken ct = default) where T : class => inner.ReloadAsync(entity, ct);
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => inner.SaveChangesAsync(ct);
        public async Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct) { await beforeTransaction(); return await inner.BeginTransactionAsync(ct); }
        public Task<IDbContextTransaction> BeginTransactionAsync(System.Data.IsolationLevel isolation, CancellationToken ct) => inner.BeginTransactionAsync(isolation, ct);
    }

    [Fact]
    public async Task GoogleRechecksBlockedStateInsideTheSessionTransaction()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var verifier = new Verifier(); var auth = Service(db, verifier);
            await auth.RegisterAsync(new("google@example.test", Password, "Existing Buyer"), default);
            var wrapped = new BeforeTransactionStore(new CommerceStore(db), async () => {
                await using var moderation = new ApplicationDbContext(options);
                var account = await moderation.Accounts.SingleAsync(); account.Status = 0; await moderation.SaveChangesAsync();
            });
            var checkedAuth = new AuthService(wrapped, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["Jwt:Issuer"] = "tests", ["Jwt:Audience"] = "tests", ["Jwt:SigningKey"] = "test-only-google-auth-signing-key-012345678901234567890123456789", ["Jwt:AccessTokenMinutes"] = "15", ["Jwt:RefreshTokenDays"] = "30"
            }).Build(), new RegisterValidator(), new LoginValidator(), new ProfileValidator(), verifier);
            var error = await Assert.ThrowsAsync<BusinessException>(() => checkedAuth.GoogleLoginAsync(new("valid-google-token", Password: Password), default));
            Assert.Equal(401, error.StatusCode); Assert.Empty(await db.RefreshTokens.ToArrayAsync());
        });
    }

    [Theory]
    [InlineData("buyer", "Customer", 0)]
    [InlineData("seller", "Seller", 1)]
    public async Task FirstGoogleLoginCreatesCompleteAccountAndReplayDoesNotDuplicate(string application, string role, int stores)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var verifier = new Verifier(); var auth = Service(db, verifier);
            var result = await auth.GoogleLoginAsync(new("valid-google-token", application, RegistrationDeviceId: "google-device"), default);
            Assert.False(result.RequiresPassword); var session = Assert.IsType<AuthResult>(result.Session);
            Assert.Equal(new[] { role }, session.User.Roles); Assert.True(session.User.EmailVerified);
            Assert.NotEmpty(session.AccessToken); Assert.NotEmpty(session.RefreshToken);
            Assert.Equal("google-subject", (await db.Accounts.SingleAsync()).GoogleSubject);
            Assert.Equal("google-device", (await db.Users.SingleAsync()).RegistrationDeviceId);
            Assert.Single(await db.Set<UserWallet>().ToArrayAsync()); Assert.Single(await db.UserMemberships.ToArrayAsync());
            Assert.Equal(stores, await db.Stores.CountAsync());
            var replay = await auth.GoogleLoginAsync(new("valid-google-token", application), default);
            Assert.Equal(session.User.AccountId, replay.Session!.User.AccountId);
            Assert.Single(await db.Accounts.ToArrayAsync()); Assert.Single(await db.Set<UserWallet>().ToArrayAsync());
            Assert.Equal(stores, await db.Stores.CountAsync());
        });
    }

    [Fact]
    public async Task ExistingEmailRequiresPasswordAndStableGoogleSubjectWinsOverChangedEmail()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var verifier = new Verifier(); var auth = Service(db, verifier);
            var existing = await auth.RegisterAsync(new("google@example.test", Password, "Existing Buyer"), default);
            var pending = await auth.GoogleLoginAsync(new("valid-google-token"), default);
            Assert.True(pending.RequiresPassword); Assert.Null(pending.Session);
            Assert.Null((await db.Accounts.SingleAsync()).GoogleSubject); Assert.Empty(await db.RefreshTokens.ToArrayAsync());
            var wrong = await Assert.ThrowsAsync<BusinessException>(() => auth.GoogleLoginAsync(new("valid-google-token", Password: "WrongPassword"), default));
            Assert.Equal(401, wrong.StatusCode);
            var linked = await auth.GoogleLoginAsync(new("valid-google-token", Password: Password), default);
            Assert.Equal(existing.User.AccountId, linked.Session!.User.AccountId);
            verifier.Identity = verifier.Identity with { Email = "changed@example.test" };
            var replay = await auth.GoogleLoginAsync(new("valid-google-token", "seller"), default);
            Assert.Equal(existing.User.AccountId, replay.Session!.User.AccountId);
            Assert.Equal("google@example.test", replay.Session.User.Email);
            Assert.Equal(new[] { "Customer" }, replay.Session.User.Roles); Assert.Empty(await db.Stores.ToArrayAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GoogleCannotReactivateBlockedOrDeletedAccounts(bool deleted)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var verifier = new Verifier(); var auth = Service(db, verifier);
            await auth.RegisterAsync(new("google@example.test", Password, "Existing Buyer"), default);
            var account = await db.Accounts.SingleAsync(); account.Status = 0; account.IsDeleted = deleted; await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(() => auth.GoogleLoginAsync(new("valid-google-token", Password: Password), default));
            Assert.Single(await db.Accounts.IgnoreQueryFilters().ToArrayAsync()); Assert.Empty(await db.RefreshTokens.ToArrayAsync());
        });
    }

    [Fact]
    public async Task InvalidTokensAndAnotherGoogleIdentityCannotTakeOverAnAccount()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var verifier = new Verifier(); var auth = Service(db, verifier);
            await Assert.ThrowsAsync<BusinessException>(() => auth.GoogleLoginAsync(new("invalid"), default));
            Assert.Empty(await db.Accounts.ToArrayAsync());
            await auth.GoogleLoginAsync(new("valid-google-token"), default);
            verifier.Identity = verifier.Identity with { Subject = "different-subject" };
            await Assert.ThrowsAsync<BusinessException>(() => auth.GoogleLoginAsync(new("valid-google-token", Password: Password), default));
            Assert.Equal("google-subject", (await db.Accounts.SingleAsync()).GoogleSubject);
        });
    }

    [Fact]
    public async Task MissingGoogleConfigurationNeverAcceptsAnArbitraryToken()
    {
        var verifier = new GoogleIdentityVerifier(new ConfigurationBuilder().Build());
        var error = await Assert.ThrowsAsync<BusinessException>(() => verifier.VerifyAsync("anything", default));
        Assert.Equal(503, error.StatusCode);
    }
}
