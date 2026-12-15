using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AccountSecurityService
{
    private static readonly string[] RecoveryActions = ["RESET_PASSWORD", "RESET_PASSWORD_CODE", "RESET_PASSWORD_OTP", "CHANGE_PASSWORD_CODE"];
    private async Task InvalidateRecoveryAsync(Guid accountId, CancellationToken ct)
    {
        foreach (var row in await store.Set<AccountActionToken>().Where(x => x.AccountId == accountId && RecoveryActions.Contains(x.Action) && x.UsedAt == null).ToListAsync(ct))
            row.UsedAt = DateTimeOffset.UtcNow;
    }
    private static string RecoveryEmail(string email)
    {
        var normalized = email?.Trim().ToLowerInvariant() ?? "";
        if (normalized.Length > 255 || !MailAddress.TryCreate(normalized, out var address) || address.Address != normalized || !normalized.Contains('.'))
            throw new BusinessException("Email không hợp lệ", 400);
        return normalized;
    }
    private string CodeHash(Guid id, string code)
    {
        var key = config["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32) throw new BusinessException("Chưa cấu hình bảo mật xác minh email", 503);
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes($"password-recovery:{id:N}:{code}")));
    }

    public async Task<PasswordResetCodeResult> RequestResetCodeAsync(ForgotPasswordRequest input, CancellationToken ct)
    {
        var email = RecoveryEmail(input.Email);
        var account = await store.Set<Account>().SingleOrDefaultAsync(x => x.Email == email && x.Status == 1, ct)
            ?? throw new BusinessException("Email chưa được đăng ký hoặc tài khoản không khả dụng", 404);
        Mail.RequireConfiguration();
        var code = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6", CultureInfo.InvariantCulture);
        var now = DateTimeOffset.UtcNow;
        var row = new AccountActionToken { AccountId = account.Id, Action = "RESET_PASSWORD_CODE", CreatedAt = now, ExpiresAt = now.AddMinutes(10) };
        row.TokenHash = CodeHash(row.Id, code);
        await using (var tx = await store.BeginTransactionAsync(ct))
        {
            if (await store.Set<AccountActionToken>().AnyAsync(x => x.AccountId == account.Id && x.Action == "RESET_PASSWORD_CODE" && x.CreatedAt > now.AddSeconds(-60), ct))
                throw new BusinessException("Vui lòng chờ 60 giây trước khi gửi lại mã", 429);
            await InvalidateRecoveryAsync(account.Id, ct);
            store.Set<AccountActionToken>().Add(row);
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        try
        {
            await Mail.SendAsync(email, "BCOBCA — Mã xác minh đặt lại mật khẩu",
                $"Mã xác minh của bạn là: {code}\nMã có hiệu lực trong 10 phút và chỉ được sử dụng một lần. Không chia sẻ mã này với bất kỳ ai.\nNếu bạn không yêu cầu đặt lại mật khẩu, hãy bỏ qua email này.", ct);
        }
        catch
        {
            row.UsedAt = DateTimeOffset.UtcNow; row.Action = "RESET_CODE_SEND_FAILED";
            await store.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        return new(row.Id, row.ExpiresAt);
    }

    public async Task<PasswordResetGrant> VerifyResetCodeAsync(VerifyPasswordResetCodeRequest input, CancellationToken ct)
    {
        var email = RecoveryEmail(input.Email);
        if (input.ChallengeId == Guid.Empty || input.Code is null || !Regex.IsMatch(input.Code, "^[0-9]{6}$"))
            throw new BusinessException("Nhập mã xác minh gồm 6 chữ số", 400);
        await using var tx = await store.BeginTransactionAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var row = await store.Set<AccountActionToken>().SingleOrDefaultAsync(x => x.Id == input.ChallengeId && x.Action == "RESET_PASSWORD_CODE" && x.UsedAt == null && x.ExpiresAt > now && x.FailedAttempts < 5, ct)
            ?? throw new BusinessException("Mã không hợp lệ, đã hết hạn hoặc đã nhập sai quá số lần. Vui lòng gửi lại mã", 400);
        var account = await store.Set<Account>().SingleOrDefaultAsync(x => x.Id == row.AccountId && x.Email == email && x.Status == 1, ct)
            ?? throw new BusinessException("Mã xác minh không hợp lệ", 400);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(row.TokenHash), Convert.FromHexString(CodeHash(row.Id, input.Code))))
        {
            row.FailedAttempts++;
            if (row.FailedAttempts >= 5) row.UsedAt = now;
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            throw new BusinessException(row.FailedAttempts >= 5 ? "Bạn đã nhập sai 5 lần. Vui lòng gửi lại mã" : "Mã xác minh không đúng", 400);
        }
        row.UsedAt = now;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        store.Set<AccountActionToken>().Add(new() { AccountId = account.Id, Action = "RESET_PASSWORD_OTP", TokenHash = Hash(token), CreatedAt = now, ExpiresAt = now.AddMinutes(10) });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new(token);
    }

    public Task CompleteResetAsync(CompletePasswordResetRequest input, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(input.ConfirmPassword) || input.NewPassword != input.ConfirmPassword)
            throw new BusinessException("Mật khẩu xác nhận không khớp", 400);
        return ResetCoreAsync(new(input.Token, input.NewPassword), "RESET_PASSWORD_OTP", ct);
    }
}
