using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PlatformWalletService(ICommerceStore store)
{
    private IQueryable<FinanceRecordDto> Economics(bool settled = true) => PlatformEconomicEvents.Query(store, settled).Where(e => e.CreatedAt <= DateTimeOffset.UtcNow);
    private async Task RequireAdmin(Guid actor, CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(a => a.Id == actor && a.Status == 1 && (a.Role == "Admin" || a.Role == "SuperAdmin"), ct))
            throw new BusinessException("Cần quyền quản trị ví sàn.", 403);
    }
    private async Task<PlatformWallet> Lock(CancellationToken ct)
    {
        var wallet = await store.Set<PlatformWallet>().FromSqlInterpolated($"SELECT * FROM \"PlatformWallets\" WHERE \"Id\" = {PlatformWallet.SingletonId} FOR UPDATE").SingleAsync(ct);
        // A revision write forces stale serializable snapshots to fail instead of overspending.
        wallet.Revision = Guid.NewGuid(); wallet.UpdatedAt = DateTimeOffset.UtcNow;
        return wallet;
    }
    private void Entry(Guid actor, string type, string reference, string description, Guid source, decimal cash = 0, decimal held = 0)
        => store.Set<PlatformWalletEntry>().Add(new() { ActorAccountId = actor, Type = type, Reference = reference, Description = description, SourceId = source, CashDelta = cash, HeldDelta = held });
    private async Task<(decimal Total, decimal Held)> Balances(CancellationToken ct)
    {
        var econ = Economics();
        var total = await econ.SumAsync(e => e.Category == "REVENUE" ? e.Amount : -e.Amount, ct)
            + await store.Set<PlatformWalletEntry>().SumAsync(e => e.CashDelta, ct);
        var held = await store.Set<PlatformWalletEntry>().SumAsync(e => e.HeldDelta, ct)
            + await store.Set<AffiliateSponsorship>().SumAsync(s => s.CommittedAmount, ct)
            + await ShippingHolds().SumAsync(s => s.Amount, ct);
        return (total, held);
    }
    private sealed class ShippingWalletHold
    {
        public Guid Id { get; init; } public decimal Amount { get; init; }
        public string Reference { get; init; } = ""; public string Reason { get; init; } = "";
    }
    private IQueryable<ShippingWalletHold> ShippingHolds() =>
        from charge in store.Set<ShippingCharge>() join shipment in store.Set<Shipment>() on charge.ShipmentId equals shipment.Id
        join order in store.Set<Order>() on shipment.OrderId equals order.Id
        where charge.Payer == "PLATFORM" && charge.ActualAmount == null && charge.Reference.StartsWith("estimate:")
        let totalQuote = (from other in store.Set<ShippingCharge>() join otherShipment in store.Set<Shipment>() on other.ShipmentId equals otherShipment.Id
            where otherShipment.OrderId == shipment.OrderId && other.Payer == "PLATFORM" && other.ActualAmount == null && other.Reference.StartsWith("estimate:") select (decimal?)other.EstimatedAmount).Sum() ?? 0
        let coverage = (from application in store.Set<OrderVoucherApplication>() join voucher in store.Set<Voucher>() on application.VoucherId equals voucher.Id
            where application.OrderId == shipment.OrderId && voucher.DiscountType == "SHIPPING"
                && store.Set<PlatformVoucherBudget>().Any(b => b.VoucherId == voucher.Id)
                && store.Set<VoucherUsage>().Any(u => u.VoucherId == voucher.Id && u.OrderId == shipment.OrderId && u.Status == "APPLIED")
            select (decimal?)application.DiscountAmount).Sum() ?? 0
        select new ShippingWalletHold { Id = charge.Id, Reference = charge.Reference, Reason = charge.Reason,
            Amount = decimal.Round(Math.Max(0, charge.EstimatedAmount - (totalQuote > 0 ? Math.Min(totalQuote, coverage + Math.Max(0, order.ShippingFee - order.ShippingDiscountAmount)) * charge.EstimatedAmount / totalQuote : 0)), 2) };

    public async Task<PlatformWalletOverview> OverviewAsync(Guid actor, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (start, end) = Range(from, to);
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(actor, ct);
        var wallet = await Lock(ct); await SynchronizeBudgets(actor, ct); await store.SaveChangesAsync(ct);
        var balance = await Balances(ct); var economic = Economics();
        var pending = await Economics(false).Where(e => e.Category == "REVENUE").SumAsync(e => e.Amount, ct)
            - await economic.Where(e => e.Category == "REVENUE").SumAsync(e => e.Amount, ct);
        var period = economic.Where(e => e.CreatedAt >= start && e.CreatedAt < end);
        var income = await period.Where(e => e.Category == "REVENUE").SumAsync(e => e.Amount, ct);
        var cost = await period.Where(e => e.Category == "COST").SumAsync(e => e.Amount, ct);
        var manual = store.Set<PlatformWalletEntry>().Where(e => e.CreatedAt >= start && e.CreatedAt < end);
        cost -= await manual.Where(e => e.Type == "EXPENSE").SumAsync(e => e.CashDelta, ct);
        var topups = await manual.Where(e => e.Type == "TOPUP").SumAsync(e => e.CashDelta, ct);
        var withdrawn = -await manual.Where(e => e.Type == "WITHDRAW").SumAsync(e => e.CashDelta, ct);
        var days = await period.GroupBy(e => e.CreatedAt.AddHours(7).Date).Select(g => new { Date = g.Key, Income = g.Where(e => e.Category == "REVENUE").Sum(e => e.Amount), Cost = g.Where(e => e.Category == "COST").Sum(e => e.Amount) }).ToArrayAsync(ct);
        var expenseDays = await manual.Where(e => e.Type == "EXPENSE").GroupBy(e => e.CreatedAt.AddHours(7).Date).Select(g => new { Date = g.Key, Cost = -g.Sum(e => e.CashDelta) }).ToArrayAsync(ct);
        var daily = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(i => {
            var date = from.AddDays(i); var day = days.FirstOrDefault(d => DateOnly.FromDateTime(d.Date) == date);
            return new PlatformWalletDay(date.ToString("yyyy-MM-dd"), day?.Income ?? 0, (day?.Cost ?? 0) + (expenseDays.FirstOrDefault(d => DateOnly.FromDateTime(d.Date) == date)?.Cost ?? 0));
        }).ToArray();
        var holds = new List<PlatformWalletHold>();
        holds.AddRange(await (from b in store.Set<PlatformVoucherBudget>() join v in store.Set<Voucher>() on b.VoucherId equals v.Id where b.HeldAmount > 0
            select new PlatformWalletHold(v.Id, "VOUCHER", v.Code, b.HeldAmount, v.Description)).ToArrayAsync(ct));
        holds.AddRange(await store.Set<AffiliateSponsorship>().Where(s => s.CommittedAmount > 0).Select(s => new PlatformWalletHold(s.Id, "AFFILIATE", s.Name, s.CommittedAmount, "Hoa hồng sàn tài trợ đang chờ ghi nhận")).ToArrayAsync(ct));
        holds.AddRange(await ShippingHolds().Where(s => s.Amount > 0).Select(s => new PlatformWalletHold(s.Id, "SHIPPING", s.Reference, s.Amount, s.Reason)).ToArrayAsync(ct));
        var requests = await store.Set<PlatformWalletRequest>().AsNoTracking().Where(r => r.Status == "PENDING").OrderByDescending(r => r.CreatedAt).ToArrayAsync(ct);
        holds.AddRange(requests.Where(r => r.Kind != "TOPUP").Select(r => new PlatformWalletHold(r.Id, r.Kind, r.Kind == "WITHDRAW" ? "Yêu cầu rút tiền" : "Khoản chi chờ xác nhận", r.Amount, r.Note)));
        var notices = new List<string>();
        if (balance.Total - balance.Held < 0) notices.Add("Khả dụng đang âm do chi phí/nghĩa vụ đã ghi nhận. Cần bổ sung vốn và đối soát trước khi chi thêm.");
        var legacy = await store.Set<Voucher>().CountAsync(v => v.StoreId == null && (v.Status == "ACTIVE" || v.Status == "MEMBER_OFFER") && v.ExpiresAt > DateTimeOffset.UtcNow && !store.Set<PlatformVoucherBudget>().Any(b => b.VoucherId == v.Id), ct);
        if (legacy > 0) notices.Add($"{legacy} voucher cũ chưa có ngân sách tạm giữ. Cần rà soát; hệ thống không tự tạo tiền để bù ngân sách lịch sử.");
        if (requests.Length > 0) notices.Add($"{requests.Length} yêu cầu nạp/rút/chi đang chờ xác nhận giao dịch ngân hàng.");
        if (string.IsNullOrEmpty(wallet.AccountNumber)) notices.Add("Chưa thiết lập tài khoản ngân hàng nhận tiền.");
        var history = await TransactionsCore(start, end, 1, 6, "ALL", "", ct);
        await tx.CommitAsync(ct);
        return new(balance.Total - balance.Held, balance.Held, balance.Total, Math.Max(0, pending), DateTimeOffset.UtcNow,
            new(wallet.BankName, wallet.AccountNumber, wallet.AccountHolder), new(income, cost, income - cost, topups, withdrawn), daily, holds.ToArray(), history.Items.ToArray(), requests.Select(MapRequest).ToArray(), notices.ToArray());
    }

    private static (DateTimeOffset Start, DateTimeOffset End) Range(DateOnly from, DateOnly to)
    {
        if (from.Year < 2000 || from > to || to > CommerceRules.VietnamDate(DateTimeOffset.UtcNow) || to.DayNumber - from.DayNumber > 365)
            throw new BusinessException("Khoảng ngày không hợp lệ, tối đa 366 ngày và không vượt hôm nay.");
        return (new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime(), new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime());
    }
    private static PlatformWalletRequestDto MapRequest(PlatformWalletRequest r) => new(r.Id, r.Kind, r.Amount, r.Status, r.Note, new(r.BankName, r.AccountNumber, r.AccountHolder), r.TransferReference, r.CreatedAt, r.CompletedAt);
}
