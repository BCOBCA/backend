using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AccountSecurityService
{
    private async Task<Account> ValidateChangeAsync(Guid accountId, ChangePasswordRequest input, CancellationToken ct)
    {
        ValidatePassword(input.NewPassword);
        if (string.IsNullOrEmpty(input.ConfirmPassword) || input.NewPassword != input.ConfirmPassword)
            throw new BusinessException("Mật khẩu xác nhận không khớp", 400);
        var account = await store.Set<Account>().SingleOrDefaultAsync(x => x.Id == accountId && x.Status == 1, ct)
            ?? throw new BusinessException("Tài khoản không khả dụng", 400);
        if (string.IsNullOrEmpty(input.CurrentPassword) || input.CurrentPassword.Length > 128 || string.IsNullOrEmpty(account.PasswordHash)
            || hasher.VerifyHashedPassword(account, account.PasswordHash, input.CurrentPassword) == PasswordVerificationResult.Failed)
            throw new BusinessException("Mật khẩu hiện tại không đúng", 400);
        return account;
    }

    private string ChangeCodeHash(AccountActionToken row, Account account, string password, string code)
        => CodeHash(row.Id, $"change:{account.Id:N}:{account.Email}:{account.PasswordHash}:{Hash(password)}:{code}");

    public async Task<PasswordChangeCodeResult> ChangeAsync(Guid accountId, ChangePasswordRequest input, CancellationToken ct)
    {
        AccountActionToken row;
        string email, code;
        await using (var tx = await store.BeginTransactionAsync(ct))
        {
            var account = await ValidateChangeAsync(accountId, input, ct);
            email = RecoveryEmail(account.Email);
            Mail.RequireConfiguration();
            var now = DateTimeOffset.UtcNow;
            if (await store.Set<AccountActionToken>().AnyAsync(x => x.AccountId == accountId && x.Action == "CHANGE_PASSWORD_CODE" && x.CreatedAt > now.AddSeconds(-60), ct))
                throw new BusinessException("Vui lòng chờ 60 giây trước khi gửi lại mã", 429);
            foreach (var previous in await store.Set<AccountActionToken>().Where(x => x.AccountId == accountId && x.Action == "CHANGE_PASSWORD_CODE" && x.UsedAt == null).ToListAsync(ct)) previous.UsedAt = now;
            code = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6", CultureInfo.InvariantCulture);
            row = new AccountActionToken { AccountId = accountId, Action = "CHANGE_PASSWORD_CODE", CreatedAt = now, ExpiresAt = now.AddMinutes(10) };
            row.TokenHash = ChangeCodeHash(row, account, input.NewPassword, code);
            store.Set<AccountActionToken>().Add(row);
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        try
        {
            await Mail.SendAsync(email, "BCOBCA — Mã OTP xác nhận đổi mật khẩu",
                $"Mã OTP xác nhận đổi mật khẩu của bạn là: {code}\nMã có hiệu lực trong 10 phút và chỉ sử dụng một lần. Không chia sẻ mã với bất kỳ ai.\nMật khẩu chưa được thay đổi. Nếu bạn không yêu cầu, hãy bỏ qua email này và kiểm tra bảo mật tài khoản.", ct);
        }
        catch
        {
            row.UsedAt = DateTimeOffset.UtcNow; row.Action = "CHANGE_PASSWORD_SEND_FAILED";
            await store.SaveChangesAsync(CancellationToken.None); throw;
        }
        var at = email.IndexOf('@');
        return new(row.Id, row.ExpiresAt, email[..1] + "***" + email[at..]);
    }

    public async Task ConfirmChangeAsync(Guid accountId, ConfirmPasswordChangeRequest input, CancellationToken ct)
    {
        if (input.ChallengeId == Guid.Empty || input.Code is null || !Regex.IsMatch(input.Code, "^[0-9]{6}$"))
            throw new BusinessException("Nhập mã OTP gồm 6 chữ số", 400);
        await using var tx = await store.BeginTransactionAsync(ct);
        var account = await ValidateChangeAsync(accountId, new(input.CurrentPassword, input.NewPassword, input.ConfirmPassword), ct);
        var now = DateTimeOffset.UtcNow;
        var row = await store.Set<AccountActionToken>().SingleOrDefaultAsync(x => x.Id == input.ChallengeId && x.AccountId == accountId
            && x.Action == "CHANGE_PASSWORD_CODE" && x.UsedAt == null && x.ExpiresAt > now && x.FailedAttempts < 5, ct)
            ?? throw new BusinessException("Mã không hợp lệ, đã hết hạn hoặc đã nhập sai quá số lần. Vui lòng gửi lại mã", 400);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(row.TokenHash), Convert.FromHexString(ChangeCodeHash(row, account, input.NewPassword, input.Code))))
        {
            row.FailedAttempts++;
            if (row.FailedAttempts >= 5) row.UsedAt = now;
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            throw new BusinessException(row.FailedAttempts >= 5 ? "Bạn đã nhập sai 5 lần. Vui lòng gửi lại mã" : "Mã OTP không đúng hoặc yêu cầu đã thay đổi", 400);
        }
        account.PasswordHash = hasher.HashPassword(account, input.NewPassword); account.UpdatedAt = now;
        await RevokeAllAsync(accountId, ct);
        await InvalidateRecoveryAsync(accountId, ct);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
