namespace BCOBCA.BLL.Common;

public static class ReferralManagementRules
{
    public static bool CanReadEvidence(string role) => role == "SuperAdmin";
    public static decimal? Change(int current, int previous) => previous == 0 ? null : decimal.Round((current - previous) * 100m / previous, 1);
    public static string? Metadata(string? value, int maximum)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Length > maximum || value.Any(char.IsControl)) throw new BusinessException("Thông tin thiết bị đăng ký không hợp lệ");
        return value;
    }
}
