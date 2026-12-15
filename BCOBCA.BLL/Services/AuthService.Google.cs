using System.Security.Cryptography;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AuthService
{
    public async Task<GoogleLoginResult> GoogleLoginAsync(GoogleLoginRequest input, CancellationToken ct)
    {
        if (input.Application is not ("buyer" or "seller") || input.Password?.Length > 128 || input.DeviceName is null || input.DeviceName.Length > 150)
            throw new BusinessException("Yêu cầu đăng nhập Google không hợp lệ.", 400);
        if (googleIdentityVerifier is null) throw new BusinessException("Đăng nhập Google chưa được cấu hình.", 503);
        var identity = await googleIdentityVerifier.VerifyAsync(input.IdToken, ct);
        var account = await FindGoogleAccountAsync(identity.Subject, identity.Email, ct);
        if (account is null)
        {
            // Reuse all registration metadata, wallets, memberships and seller rules.
            // An unknown random password cannot be used to enter a Google-only account.
            var password = "Aa9!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            await RegisterCoreAsync(new RegisterRequest(identity.Email, password, identity.Name, ReferralCode: input.ReferralCode,
                RegistrationDeviceId: input.RegistrationDeviceId, RegistrationPlatform: input.RegistrationPlatform, RegistrationOs: input.RegistrationOs)
                { RegistrationIpAddress = input.RegistrationIpAddress }, input.Application == "seller", ct, identity);
        }
        await using var tx = await store.BeginTransactionAsync(ct);
        account = await FindGoogleAccountAsync(identity.Subject, identity.Email, ct)
            ?? throw new BusinessException("Không tìm thấy tài khoản.", 401);
        // A tracked account may predate this transaction (registration or lookup).
        // Re-read moderation and link state inside the session transaction.
        await store.ReloadAsync(account, ct);
        if (account.IsDeleted || account.Status != 1) throw new BusinessException("Tài khoản không khả dụng.", 401);
        if (account.GoogleSubject is null)
        {
            if (string.IsNullOrEmpty(input.Password)) return new(true);
            if (hasher.VerifyHashedPassword(account, account.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
                throw new BusinessException("Mật khẩu tài khoản hiện tại không đúng.", 401);
            account.GoogleSubject = identity.Subject; account.EmailVerified = true; account.UpdatedAt = DateTimeOffset.UtcNow;
            store.Set<AuditLog>().Add(new() { AccountId = account.Id, Action = "GOOGLE_ACCOUNT_LINKED", EntityType = "Account", EntityId = account.Id, CreatedAt = DateTimeOffset.UtcNow });
        }
        else if (account.GoogleSubject != identity.Subject)
            throw new BusinessException("Tài khoản đã liên kết với một tài khoản Google khác.", 409);
        account.LastLoginAt = DateTimeOffset.UtcNow;
        var session = await IssueAsync(account, Guid.NewGuid(), input.DeviceName, ct);
        await tx.CommitAsync(ct);
        return new(false, session);
    }

    private async Task<Account?> FindGoogleAccountAsync(string subject, string email, CancellationToken ct)
        => await store.Set<Account>().IgnoreQueryFilters().SingleOrDefaultAsync(a => a.GoogleSubject == subject, ct)
            ?? await store.Set<Account>().IgnoreQueryFilters().SingleOrDefaultAsync(a => a.Email == email, ct);
}
