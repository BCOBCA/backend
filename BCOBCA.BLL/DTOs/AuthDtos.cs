namespace BCOBCA.BLL.DTOs;

public sealed record RegisterRequest(string Email, string Password, string FullName, string Phone = "", string? ReferralCode = null, string? RegistrationDeviceId = null, string? RegistrationPlatform = null, string? RegistrationOs = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? RegistrationIpAddress { get; init; }
}
public sealed record LoginRequest(string Identifier, string Password, string DeviceName = "BCOBCA");
public sealed record GoogleLoginRequest(string IdToken, string Application = "buyer", string? Password = null, string? ReferralCode = null,
    string? RegistrationDeviceId = null, string? RegistrationPlatform = null, string? RegistrationOs = null, string DeviceName = "BCOBCA Google")
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? RegistrationIpAddress { get; init; }
}
public sealed record GoogleLoginResult(bool RequiresPassword, AuthResult? Session = null);
public sealed record RefreshRequest(string? RefreshToken);
public sealed record AuthResult(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, ProfileDto User);
public sealed record RegistrationResult(ProfileDto User);
public sealed record RegistrationConfirmationDto(string Message = "Đăng ký thành công. Vui lòng đăng nhập để tiếp tục.");
public sealed record ProfileDto(Guid Id, Guid AccountId, string Email, string Phone, string FullName, string AvatarUrl, string ReferralCode, IReadOnlyList<string> Roles, string Nickname = "", string CoverUrl = "", short Gender = 0, DateOnly? DateOfBirth = null, Guid? ReferredByUserId = null, string? ReferrerNickname = null, DateTimeOffset? CreatedAt = null, DateTimeOffset? UpdatedAt = null, short Status = 1, bool EmailVerified = false, bool PhoneVerified = false);
public sealed record UpdateProfileRequest(string FullName, string Phone, string Nickname = "", string AvatarUrl = "", string? CoverUrl = null, short? Gender = null, string? DateOfBirth = null);
public sealed record AddressRequest(string RecipientName, string Phone, string ProvinceCode, string WardCode, string AddressLine, bool IsDefault);
public sealed record AddressDto(Guid Id, string RecipientName, string Phone, string ProvinceCode, string WardCode, string AddressLine, bool IsDefault);
