using System.Globalization;
using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Common;

public static class ReferralProgramRules
{
    public const string LegacyMonthly = "LEGACY_MONTHLY";
    public const string MonthlyTop = "MONTHLY_TOP";
    public const string AnnualRank = "ANNUAL_RANK";
    public const int TopLimit = 50;
    public static void ValidatePeriodType(string periodType)
    {
        if (periodType is not (LegacyMonthly or MonthlyTop or AnnualRank)) throw new BusinessException("Loại kỳ giới thiệu không hợp lệ");
    }
    public static string Year(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(7)).Year.ToString(CultureInfo.InvariantCulture);
    public static string Month(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static (DateTimeOffset Start, DateTimeOffset End) Range(string month, string periodType = LegacyMonthly)
    {
        ValidatePeriodType(periodType);
        if (periodType == AnnualRank)
        {
            if (month is not { Length: 4 } || !int.TryParse(month, NumberStyles.None, CultureInfo.InvariantCulture, out var year) || year is < 2000 or > 9998) throw new BusinessException("Năm chương trình không hợp lệ");
            var beginning = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.FromHours(7));
            return (beginning.ToUniversalTime(), beginning.AddYears(1).ToUniversalTime());
        }
        if (month is null || !DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || day.Year is < 2000 or > 9998)
            throw new BusinessException("Tháng chương trình không hợp lệ");
        var start = new DateTimeOffset(day.Year, day.Month, 1, 0, 0, 0, TimeSpan.FromHours(7));
        return (start.ToUniversalTime(), start.AddMonths(1).ToUniversalTime());
    }

    public static void Validate(ReferralConfigurationDto input, string periodType = LegacyMonthly, bool publication = false)
    {
        ValidatePeriodType(periodType);
        var monthlyTop = periodType == MonthlyTop;
        var annualRank = periodType == AnnualRank;
        if (input.MinOrderAmount < 0 || input.Budget < 0 || input.Budget > 9999999999999999m || decimal.Round(input.Budget, 2) != input.Budget
            || decimal.Round(input.MinOrderAmount, 2) != input.MinOrderAmount || (periodType != LegacyMonthly ? input.MaximumParticipants != 0 : input.MaximumParticipants is < 1 or > 1000000)
            || input.Ranks is null || input.Ranks.Count != (monthlyTop ? 0 : 5) || input.Ranks.Any(r => r is null) || input.TopRewards is null || input.TopRewards.Count > 100 || input.TopRewards.Any(t => t is null)
            || periodType == AnnualRank && input.TopRewards.Count != 0)
            throw new BusinessException("Cấu hình chương trình không hợp lệ");
        var ranks = input.Ranks.OrderBy(r => r.Rank).ToArray();
        for (var i = 0; i < ranks.Length; i++)
        {
            var rank = ranks[i];
            if (rank.Rank != i + 1 || string.IsNullOrWhiteSpace(rank.Name) || rank.Name.Length > 100 || rank.Icon is null || rank.Icon.Length > 50 || rank.Color is null || rank.Color.Length > 30
                || (i == 0 ? annualRank ? rank.MinSuccessfulReferrals < 1 : rank.MinSuccessfulReferrals != 0 : rank.MinSuccessfulReferrals <= ranks[i - 1].MinSuccessfulReferrals))
                throw new BusinessException(annualRank ? "Cần 5 hạng với mốc dương và tăng dần" : "Cần 5 hạng với mốc từ 0 và tăng dần");
            if (rank.Reward is { } reward) ValidateReward(reward);
            if (annualRank)
            {
                var items = RewardItems(rank);
                if (rank.Reward is not null || items.Count is < 1 or > 20 || items.Sum(r => r.Quantity) > 1000 || items.Where(r => !r.IsInline).Select(r => r.VoucherId).Distinct().Count() != items.Count(r => !r.IsInline)) throw new BusinessException("Mỗi hạng năm cần một bộ voucher gồm các mẫu khác nhau");
                foreach (var item in items) { ValidateReward(item); if (item.MinSuccessfulReferrals != rank.MinSuccessfulReferrals) throw new BusinessException("Điều kiện của từng voucher trong bộ phải trùng mốc hạng"); }
            }
        }
        if (ranks.Select(r => r.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != ranks.Length) throw new BusinessException("Tên hạng không được trùng");
        var ranges = input.TopRewards.OrderBy(t => t.FromPosition).ToArray();
        for (var i = 0; i < ranges.Length; i++)
        {
            var top = ranges[i];
            if (string.IsNullOrWhiteSpace(top.Name) || top.Name.Length > 100 || top.FromPosition < 1 || top.ToPosition < top.FromPosition || top.ToPosition > (monthlyTop ? TopLimit : input.MaximumParticipants) || top.MinSuccessfulReferrals < 1
                || i > 0 && ranges[i - 1].ToPosition >= top.FromPosition)
                throw new BusinessException("Khoảng thưởng Top không hợp lệ hoặc chồng lấn");
            var items = RewardItems(top);
            if (items.Count is < 1 or > 20 || items.Where(r => !r.IsInline).Select(r => r.VoucherId).Distinct().Count() != items.Count(r => !r.IsInline) || items.Sum(r => r.Quantity) > 1000) throw new BusinessException("Invalid Top voucher bundle");
            foreach (var item in items) ValidateReward(item);
            if (monthlyTop && items.Any(r => r.MinSuccessfulReferrals != top.MinSuccessfulReferrals)) throw new BusinessException("Voucher eligibility must match Top group");
        }
        if (monthlyTop && publication && (ranges.Length == 0 || ranges[0].FromPosition != 1 || ranges[^1].ToPosition != TopLimit || ranges.Sum(t => t.ToPosition - t.FromPosition + 1) != TopLimit)) throw new BusinessException("Cần cấu hình đầy đủ các nhóm thưởng Top 1 đến Top 50 trước khi công bố");
    }

    private static void ValidateReward(ReferralRewardDto reward)
    {
        if (reward is null || !reward.IsInline && reward.VoucherId == Guid.Empty || reward.Quantity is < 1 or > 100 || reward.ValidDays is < 1 or > 365 || reward.MinSuccessfulReferrals < 1 || reward.Value < 0)
            throw new BusinessException("Voucher, số lượng, thời hạn hoặc điều kiện nhận thưởng không hợp lệ");
    }

    public static IReadOnlyList<ReferralRewardDto> RewardItems(ReferralTopRewardDto top) => top.Rewards ?? [top.Reward];
    public static IReadOnlyList<ReferralRewardDto> RewardItems(ReferralRankDto rank) => rank.Rewards ?? (rank.Reward is { } reward ? [reward] : []);
    // Counts must follow standing order: count descending, achieved-at then stable ID.
    public static IReadOnlyList<ReferralRankDto> AnnualPlacements(ReferralConfigurationDto config, IReadOnlyList<int> counts)
    {
        var remaining = config.Ranks.OrderByDescending(r => r.Rank).ToList();
        return counts.Select(count =>
        {
            var rank = remaining.FirstOrDefault(r => count > 0 && count >= r.MinSuccessfulReferrals);
            if (rank is null) return new ReferralRankDto(0, "Chưa được xếp hạng", 0, "medal", "#777985", null, []);
            remaining.Remove(rank);
            return rank;
        }).ToArray();
    }
    public static ReferralRankDto Rank(ReferralConfigurationDto config, int count) => config.Ranks.OrderBy(r => r.Rank).LastOrDefault(r => r.MinSuccessfulReferrals <= count) ?? new(0, config.Ranks.Count == 0 ? "Không áp dụng hạng tháng" : "Chưa đạt hạng", 0, "medal", "#777985", null, []);

    public static (ReferralRewardDto? Rank, ReferralRewardDto? Top) Rewards(ReferralConfigurationDto config, int count, int? position)
    {
        var rankReward = Rank(config, count).Reward;
        if (rankReward is not null && (count == 0 || count < rankReward.MinSuccessfulReferrals)) rankReward = null;
        var top = position is null || count == 0 ? null : config.TopRewards.SingleOrDefault(t => t.FromPosition <= position && position <= t.ToPosition && count >= t.MinSuccessfulReferrals)?.Reward;
        if (top is not null && count < top.MinSuccessfulReferrals) top = null;
        return (rankReward, top);
    }

    public static decimal MaximumLiability(ReferralConfigurationDto config)
        => config.MaximumParticipants * config.Ranks.Select(r => RewardItems(r).Sum(item => item.Value * item.Quantity)).DefaultIfEmpty().Max()
            + config.TopRewards.Sum(t => (t.ToPosition - t.FromPosition + 1) * RewardItems(t).Sum(r => r.Value * r.Quantity));
}
