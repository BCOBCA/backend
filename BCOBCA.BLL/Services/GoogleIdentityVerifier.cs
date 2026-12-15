using System.ComponentModel.DataAnnotations;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Interfaces;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed class GoogleIdentityVerifier(IConfiguration config) : IGoogleIdentityVerifier
{
    public async Task<GoogleIdentity> VerifyAsync(string idToken, CancellationToken ct)
    {
        var audiences = config.GetSection("Auth:Google:ClientIds").Get<string[]>() ?? [];
        if (!config.GetValue<bool>("Auth:Google:Enabled") || audiences.Length == 0 || audiences.Any(string.IsNullOrWhiteSpace))
            throw new BusinessException("Đăng nhập Google chưa được cấu hình.", 503);
        if (string.IsNullOrWhiteSpace(idToken) || idToken.Length > 16384)
            throw new BusinessException("Thông tin đăng nhập Google không hợp lệ.", 401);
        GoogleJsonWebSignature.Payload payload;
        try {
            payload = await GoogleJsonWebSignature.ValidateAsync(idToken, new GoogleJsonWebSignature.ValidationSettings { Audience = audiences }).WaitAsync(ct);
        } catch (InvalidJwtException) { throw new BusinessException("Phiên Google không hợp lệ hoặc đã hết hạn. Vui lòng đăng nhập lại.", 401); }
        var email = payload.Email?.Trim().ToLowerInvariant() ?? "";
        if (!payload.EmailVerified || string.IsNullOrWhiteSpace(payload.Subject) || payload.Subject.Length > 255
            || email.Length > 255 || !new EmailAddressAttribute().IsValid(email))
            throw new BusinessException("Google chưa xác minh email của tài khoản này.", 401);
        var name = string.IsNullOrWhiteSpace(payload.Name) ? email.Split('@')[0] : payload.Name.Trim();
        var picture = payload.Picture is { Length: <= 2000 } && Uri.TryCreate(payload.Picture, UriKind.Absolute, out var uri) && uri.Scheme == "https" ? payload.Picture : "";
        return new(payload.Subject, email, name[..Math.Min(name.Length, 150)], picture);
    }
}
