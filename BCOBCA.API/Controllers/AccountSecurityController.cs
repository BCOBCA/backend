using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BCOBCA.API.Controllers;

[ApiController, Route("api/auth"), EnableRateLimiting("auth")]
public sealed class AccountSecurityController(IAccountSecurityService security) : ControllerBase
{
    private Guid AccountId => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpPost("forgot-password")]
    public async Task<IActionResult> Forgot(ForgotPasswordRequest input, CancellationToken ct)
    {
        if (input.UseCode) return Accepted(ApiResponse<PasswordResetCodeResult>.Ok(await security.RequestResetCodeAsync(input, ct), "Đã gửi mã xác minh qua email"));
        await security.ForgotAsync(input, ct); return Accepted(ApiResponse<object>.Ok(new { }, "Nếu tài khoản tồn tại, hướng dẫn đã được gửi qua email"));
    }
    [HttpPost("password-reset/verify-code")]
    public async Task<IActionResult> VerifyResetCode(VerifyPasswordResetCodeRequest input, CancellationToken ct)
        => Ok(ApiResponse<PasswordResetGrant>.Ok(await security.VerifyResetCodeAsync(input, ct)));
    [HttpPost("password-reset/complete")]
    public async Task<IActionResult> CompleteReset(CompletePasswordResetRequest input, CancellationToken ct)
    { await security.CompleteResetAsync(input, ct); return Ok(ApiResponse<object>.Ok(new { }, "Đã đổi mật khẩu. Vui lòng đăng nhập lại")); }
    [HttpPost("reset-password")]
    public async Task<IActionResult> Reset(ResetPasswordRequest input, CancellationToken ct) { await security.ResetAsync(input, ct); return Ok(ApiResponse<object>.Ok(new { }, "Đã đặt lại mật khẩu. Vui lòng đăng nhập lại")); }
    [Authorize, HttpPost("change-password")]
    public async Task<IActionResult> Change(ChangePasswordRequest input, CancellationToken ct)
        => Accepted(ApiResponse<PasswordChangeCodeResult>.Ok(await security.ChangeAsync(AccountId, input, ct), "Đã gửi mã OTP xác nhận đổi mật khẩu"));
    [Authorize, HttpPost("change-password/confirm")]
    public async Task<IActionResult> ConfirmChange(ConfirmPasswordChangeRequest input, CancellationToken ct)
    { await security.ConfirmChangeAsync(AccountId, input, ct); return Ok(ApiResponse<object>.Ok(new { }, "Đổi mật khẩu thành công. Vui lòng đăng nhập lại")); }
    [Authorize, HttpPost("verification-email")]
    public async Task<IActionResult> Send(CancellationToken ct) { await security.SendVerificationAsync(AccountId, ct); return Accepted(ApiResponse<object>.Ok(new { })); }
    [HttpPost("verify-email")]
    public async Task<IActionResult> Verify(VerifyEmailRequest input, CancellationToken ct) { await security.VerifyAsync(input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [Authorize, HttpGet("sessions")]
    public async Task<IActionResult> Sessions(CancellationToken ct) => Ok(ApiResponse<IReadOnlyList<SessionDto>>.Ok(await security.SessionsAsync(AccountId, ct)));
    [Authorize, HttpDelete("sessions/{id:guid}")]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct) { await security.RevokeAsync(AccountId, id, ct); return Ok(ApiResponse<object>.Ok(new { })); }
}
