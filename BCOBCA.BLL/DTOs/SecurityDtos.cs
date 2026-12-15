namespace BCOBCA.BLL.DTOs;

public sealed record ForgotPasswordRequest(string Email, bool UseCode = false);
public sealed record PasswordResetCodeResult(Guid ChallengeId, DateTimeOffset ExpiresAt);
public sealed record VerifyPasswordResetCodeRequest(string Email, Guid ChallengeId, string Code);
public sealed record PasswordResetGrant(string ResetToken);
public sealed record CompletePasswordResetRequest(string Token, string NewPassword, string ConfirmPassword);
public sealed record ResetPasswordRequest(string Token, string NewPassword);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword, string ConfirmPassword = "");
public sealed record PasswordChangeCodeResult(Guid ChallengeId, DateTimeOffset ExpiresAt, string MaskedEmail);
public sealed record ConfirmPasswordChangeRequest(Guid ChallengeId, string Code, string CurrentPassword, string NewPassword, string ConfirmPassword);
public sealed record VerifyEmailRequest(string Token);
public sealed record SessionDto(Guid Id, string DeviceName, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
