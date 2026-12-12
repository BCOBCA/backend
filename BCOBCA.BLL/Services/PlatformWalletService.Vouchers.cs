using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PlatformWalletService
{
    // Called inside the same transaction that issues/updates the voucher.
    public async Task ReserveVoucherAsync(Guid actor, Voucher voucher, CancellationToken ct)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("Voucher funding requires a transaction.");
        await Lock(ct); await SynchronizeBudgets(actor, ct); await store.SaveChangesAsync(ct);
        var existing = await store.Set<PlatformVoucherBudget>().SingleOrDefaultAsync(b => b.VoucherId == voucher.Id, ct);
        var active = voucher.StoreId == null && voucher.Status is "ACTIVE" or "MEMBER_OFFER" && voucher.ExpiresAt > DateTimeOffset.UtcNow;
        if (!active && existing is null) return;
        var amount = active ? PlatformWalletRules.VoucherBudget(voucher.DiscountType, voucher.DiscountValue, voucher.MaxDiscount, voucher.UsageLimit) : 0;
        var difference = amount - (existing?.HeldAmount ?? 0);
        var balances = await Balances(ct);
        if (difference > 0 && difference > balances.Total - balances.Held) throw new BusinessException($"Không đủ ngân sách phát hành voucher. Cần thêm {difference - (balances.Total - balances.Held):N0}đ.", 409);
        if (existing is null) {
            existing = new() { VoucherId = voucher.Id, InitialAmount = amount, UnitAmount = amount / voucher.UsageLimit!.Value, Capacity = voucher.UsageLimit.Value };
            store.Set<PlatformVoucherBudget>().Add(existing);
        }
        if (amount > 0) { existing.InitialAmount = amount; existing.UnitAmount = amount / voucher.UsageLimit!.Value; existing.Capacity = voucher.UsageLimit.Value; }
        existing.HeldAmount = amount;
        if (difference != 0) Entry(actor, difference > 0 ? "HOLD" : "RELEASE", $"voucher-budget:{Guid.NewGuid()}", (difference > 0 ? "Giữ ngân sách voucher " : "Giải phóng ngân sách voucher ") + voucher.Code, voucher.Id, held: difference);
    }

    private async Task SynchronizeBudgets(Guid actor, CancellationToken ct)
    {
        var budgets = await store.Set<PlatformVoucherBudget>().ToArrayAsync(ct);
        if (budgets.Length == 0) return;
        var ids = budgets.Select(b => b.VoucherId).ToArray();
        var vouchers = await store.Set<Voucher>().AsNoTracking().Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var usages = await (from u in store.Set<VoucherUsage>() join o in store.Set<Order>() on u.OrderId equals o.Id
            where ids.Contains(u.VoucherId) && u.Status == "APPLIED" && o.Status != "CANCELLED"
            select new { u.VoucherId, u.OrderId, u.DiscountAmount }).ToArrayAsync(ct);
        var orderIds = usages.Select(u => u.OrderId).Distinct().ToArray();
        var realized = await Economics().Where(e => e.OrderId != null && orderIds.Contains(e.OrderId.Value) && e.Amount > 0
            && (e.Type == "PLATFORM_VOUCHER_COST" || e.Type == "PLATFORM_SHIPPING_COST")).Select(e => new { e.OrderId, e.Type, e.Amount }).ToArrayAsync(ct);
        var unsettledShipping = await (from charge in store.Set<ShippingCharge>() join shipment in store.Set<Shipment>() on charge.ShipmentId equals shipment.Id
            where orderIds.Contains(shipment.OrderId) && charge.ActualAmount == null && charge.Reference.StartsWith("estimate:") select shipment.OrderId).Distinct().ToArrayAsync(ct);
        foreach (var b in budgets) {
            var voucher = vouchers[b.VoucherId]; var used = usages.Where(u => u.VoucherId == b.VoucherId).ToArray();
            var kind = voucher.DiscountType == "SHIPPING" ? "PLATFORM_SHIPPING_COST" : "PLATFORM_VOUCHER_COST";
            var pending = used.Sum(u => {
                var recognized = realized.Where(e => e.OrderId == u.OrderId && e.Type == kind).Sum(e => e.Amount);
                // One seller/invoice recognizing a fraction cannot release the entire order's exposure.
                if (kind == "PLATFORM_SHIPPING_COST" && recognized > 0 && !unsettledShipping.Contains(u.OrderId)) return 0;
                return Math.Max(0, u.DiscountAmount - recognized);
            });
            var active = voucher.StoreId == null && (voucher.Status is "ACTIVE" or "MEMBER_OFFER") && voucher.ExpiresAt > DateTimeOffset.UtcNow;
            var required = PlatformWalletRules.RequiredVoucherHold(b.UnitAmount, b.Capacity, used.Length, pending, active);
            var delta = required - b.HeldAmount;
            if (delta == 0) continue;
            b.HeldAmount = required;
            Entry(actor, delta > 0 ? "HOLD" : "RELEASE", $"voucher-sync:{Guid.NewGuid()}", (delta > 0 ? "Khôi phục ngân sách " : "Đối soát / giải phóng ngân sách ") + voucher.Code, b.VoucherId, held: delta);
        }
    }

    public async Task SynchronizeAsync(CancellationToken ct)
    {
        var actor = await store.Set<Account>().Where(a => a.Status == 1 && (a.Role == "Admin" || a.Role == "SuperAdmin")).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct);
        if (actor is null) return;
        await using var tx = await store.BeginTransactionAsync(ct); await Lock(ct);
        await SynchronizeBudgets(actor.Value, ct); await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
