namespace BCOBCA.BLL.Common;

public static class PlatformWalletRules
{
    public static decimal VoucherBudget(string kind, decimal value, decimal? maximum, int? capacity)
    {
        if (capacity is null or < 1 || value <= 0 || kind is not ("FIXED" or "PERCENT" or "SHIPPING"))
            throw new BusinessException("Voucher sàn cần số lượt hữu hạn và giá trị giảm hợp lệ để giữ ngân sách.");
        var unit = kind == "PERCENT" ? maximum ?? 0 : kind == "SHIPPING" && maximum is > 0 ? Math.Min(value, maximum.Value) : value;
        if (unit <= 0 || unit != decimal.Truncate(unit) || kind == "PERCENT" && value > 100 || unit > 1000000000000m)
            throw new BusinessException("Cần mức giảm tối đa là số tiền VND nguyên để tính ngân sách.");
        var amount = unit * capacity.Value;
        if (amount > 9999999999999999m) throw new BusinessException("Ngân sách voucher vượt giới hạn.");
        return amount;
    }

    public static decimal RequiredVoucherHold(decimal unit, int capacity, int used, decimal pending, bool active)
        => (active ? Math.Max(0, capacity - used) * unit : 0) + pending;

    public static void Amount(decimal amount)
    {
        if (amount <= 0 || amount != decimal.Truncate(amount) || amount > 1000000000000m)
            throw new BusinessException("Số tiền phải là số nguyên VND từ 1 đến 1.000.000.000.000đ.");
    }
}
