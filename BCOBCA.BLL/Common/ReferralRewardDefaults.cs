using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Common;

public static class ReferralRewardDefaults
{
    public const string TemplateStatus = "REFERRAL_TEMPLATE";
    public static readonly decimal[] Denominations = [20000, 30000, 50000, 100000, 150000, 200000, 300000, 500000, 1000000];
    public static readonly decimal[] MonthlyDenominations = [50000,100000,150000,200000,300000,400000,500000];
    public static string VoucherName(decimal value) => "Voucher mua sắm " + value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + "đ";
    private static ReferralRewardDto Voucher(decimal value, int quantity, int days, int minimum, Func<decimal, Guid>? ids)
        => new(ids?.Invoke(value) ?? Guid.Empty, VoucherName(value), value, quantity, days, minimum, value * 2, "FIXED", value, null, 1);

    public static ReferralConfigurationDto Annual(Func<decimal, Guid>? ids = null)
    {
        ReferralRankDto Rank(int rank, string name, int minimum, string icon, string color, params (decimal Value, int Quantity)[] bundle)
            => new(rank, name, minimum, icon, color, null, bundle.Select(item => Voucher(item.Value, item.Quantity, 180, minimum, ids)).ToArray());
        return new(0, 0, 0,
        [
            Rank(1, "Đồng", 10, "medal", "#A66A3D", (20000,2),(30000,2)),
            Rank(2, "Bạc", 50, "award", "#64748B", (50000,2),(100000,2)),
            Rank(3, "Vàng", 150, "star", "#A36A00", (100000,2),(200000,4)),
            Rank(4, "Bạch kim", 300, "crown", "#56728A", (200000,5),(500000,4)),
            Rank(5, "Kim cương", 600, "gem", "#176C8C", (200000,5),(500000,6),(1000000,3)),
        ], []);
    }

    public static ReferralConfigurationDto Monthly(Func<decimal, Guid>? ids = null)
    {
        ReferralTopRewardDto Top(int from, int to, decimal value) => new(Guid.Parse("00000000-0000-0000-0000-" + from.ToString("D12")), from == to ? $"Top {from}" : $"Top {from}–{to}", from, to, 1, Voucher(value, 1, 30, 1, ids) with { MinOrderAmount = 0 });
        return new(0, 6100000, 0, [], [Top(1,1,500000),Top(2,2,400000),Top(3,3,300000),Top(4,10,200000),Top(11,20,150000),Top(21,30,100000),Top(31,50,50000)]);
    }
}
