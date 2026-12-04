using System.Globalization;
using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Common;

public static class ReferralProgramRules
{
    public static string Month(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static (DateTimeOffset Start, DateTimeOffset End) Range(string month)
    {
        if (month is null || !DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || day.Year is < 2000 or > 9998)
            throw new BusinessException("Tháng chương trình không hợp lệ");
        var start = new DateTimeOffset(day.Year, day.Month, 1, 0, 0, 0, TimeSpan.FromHours(7));
        return (start.ToUniversalTime(), start.AddMonths(1).ToUniversalTime());
    }

    public static void Validate(ReferralConfigurationDto input)
    {
        if (input.MinOrderAmount < 0 || input.Budget < 0 || input.Budget > 9999999999999999m || decimal.Round(input.Budget, 2) != input.Budget
            || decimal.Round(input.MinOrderAmount, 2) != input.MinOrderAmount || input.MaximumParticipants is < 1 or > 1000000
            || input.Ranks is null || input.Ranks.Count != 5 || input.Ranks.Any(r => r is null) || input.TopRewards is null || input.TopRewards.Count > 100 || input.TopRewards.Any(t => t is null))
            throw new BusinessException("Cấu hình chương trình không hợp lệ");
        var ranks = input.Ranks.OrderBy(r => r.Rank).ToArray();
        for (var i = 0; i < ranks.Length; i++)
        {
            var rank = ranks[i];
            if (rank.Rank != i + 1 || string.IsNullOrWhiteSpace(rank.Name) || rank.Name.Length > 100 || rank.Icon is null || rank.Icon.Length > 50 || rank.Color is null || rank.Color.Length > 30
                || (i == 0 ? rank.MinSuccessfulReferrals != 0 : rank.MinSuccessfulReferrals <= ranks[i - 1].MinSuccessfulReferrals))
                throw new BusinessException("Cần 5 hạng với mốc từ 0 và tăng dần");
            if (rank.Reward is { } reward) ValidateReward(reward);
        }
        if (ranks.Select(r => r.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 5) throw new BusinessException("Tên hạng không được trùng");
        var ranges = input.TopRewards.OrderBy(t => t.FromPosition).ToArray();
        for (var i = 0; i < ranges.Length; i++)
        {
            var top = ranges[i];
            if (string.IsNullOrWhiteSpace(top.Name) || top.Name.Length > 100 || top.FromPosition < 1 || top.ToPosition < top.FromPosition || top.ToPosition > input.MaximumParticipants || top.MinSuccessfulReferrals < 1
                || i > 0 && ranges[i - 1].ToPosition >= top.FromPosition)
                throw new BusinessException("Khoảng thưởng Top không hợp lệ hoặc chồng lấn");
            ValidateReward(top.Reward);
        }
    }

    private static void ValidateReward(ReferralRewardDto reward)
    {
        if (reward is null || reward.VoucherId == Guid.Empty || reward.Quantity is < 1 or > 100 || reward.ValidDays is < 1 or > 365 || reward.MinSuccessfulReferrals < 1 || reward.Value < 0)
            throw new BusinessException("Voucher, số lượng, thời hạn hoặc điều kiện nhận thưởng không hợp lệ");
    }

    public static ReferralRankDto Rank(ReferralConfigurationDto config, int count) => config.Ranks.OrderBy(r => r.Rank).Last(r => r.MinSuccessfulReferrals <= count);

    public static (ReferralRewardDto? Rank, ReferralRewardDto? Top) Rewards(ReferralConfigurationDto config, int count, int? position)
    {
        var rankReward = Rank(config, count).Reward;
        if (rankReward is not null && (count == 0 || count < rankReward.MinSuccessfulReferrals)) rankReward = null;
        var top = position is null || count == 0 ? null : config.TopRewards.SingleOrDefault(t => t.FromPosition <= position && position <= t.ToPosition && count >= t.MinSuccessfulReferrals)?.Reward;
        if (top is not null && count < top.MinSuccessfulReferrals) top = null;
        return (rankReward, top);
    }

    public static decimal MaximumLiability(ReferralConfigurationDto config)
        => config.MaximumParticipants * config.Ranks.Select(r => r.Reward is null ? 0 : r.Reward.Value * r.Reward.Quantity).DefaultIfEmpty().Max()
            + config.TopRewards.Sum(t => (t.ToPosition - t.FromPosition + 1) * t.Reward.Value * t.Reward.Quantity);
}
