using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PlatformWalletService
{
    private sealed record VoucherAllocation(Guid VoucherId, Guid OrderId, Guid? GroupId, decimal Discount, string Status, string Method, DateTimeOffset? PaidAt)
    {
        public bool Terminal => Status == "CANCELLED" || Status == "RETURNED" && Method == "COD" && PaidAt == null;
    }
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
        if (difference > 0 && difference > await CashBacking(ct) - balances.Held) throw new BusinessException("Chưa đủ tiền đã đối chiếu ngân hàng để phát hành voucher.",409);
        if (existing is null) {
            existing = new() { VoucherId = voucher.Id, InitialAmount = amount, UnitAmount = amount / voucher.UsageLimit!.Value, Capacity = voucher.UsageLimit.Value };
            store.Set<PlatformVoucherBudget>().Add(existing);
        }
        if (amount > 0) { existing.InitialAmount = amount; existing.UnitAmount = amount / voucher.UsageLimit!.Value; existing.Capacity = voucher.UsageLimit.Value; }
        existing.HeldAmount = amount;
        if (difference != 0) Entry(actor, difference > 0 ? "HOLD" : "RELEASE", $"voucher-budget:{Guid.NewGuid()}", (difference > 0 ? "Giữ ngân sách voucher " : "Giải phóng ngân sách voucher ") + voucher.Code, voucher.Id, held: difference);
    }

    private async Task SynchronizeBudgets(Guid actor, CancellationToken ct,Guid? skipAffiliate=null)
    {
        var budgets = await store.Set<PlatformVoucherBudget>().ToArrayAsync(ct);
        await SynchronizeReserves(actor,ct,skipAffiliate);
        if (budgets.Length == 0) return;
        var ids = budgets.Select(b => b.VoucherId).ToArray();
        var vouchers = await store.Set<Voucher>().AsNoTracking().Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var usages = await (from u in store.Set<VoucherUsage>() join o in store.Set<Order>() on u.OrderId equals o.Id
            join p in store.Set<Payment>() on o.Id equals p.OrderId
            where ids.Contains(u.VoucherId) && u.Status == "APPLIED"
            select new VoucherAllocation(u.VoucherId, u.OrderId, o.CheckoutGroupId, u.DiscountAmount, o.Status, p.PaymentMethod, p.PaidAt)).ToArrayAsync(ct);
        var applications = await (from a in store.Set<OrderVoucherApplication>() join o in store.Set<Order>() on a.OrderId equals o.Id
            join p in store.Set<Payment>() on o.Id equals p.OrderId where ids.Contains(a.VoucherId)
            select new VoucherAllocation(a.VoucherId, a.OrderId, o.CheckoutGroupId, a.DiscountAmount, o.Status, p.PaymentMethod, p.PaidAt)).ToArrayAsync(ct);
        var orderIds = usages.Select(u => u.OrderId).Concat(applications.Select(a => a.OrderId)).Distinct().ToArray();
        var realized = await Economics().Where(e => e.OrderId != null && orderIds.Contains(e.OrderId.Value) && e.Amount > 0
            && (e.Type == "PLATFORM_VOUCHER_COST" || e.Type == "PLATFORM_SHIPPING_COST")).Select(e => new { e.OrderId, e.Type, e.Amount }).ToArrayAsync(ct);
        var invoices = await (from fee in ShippingChargeRules.Fees(store) join shipment in store.Set<Shipment>() on fee.Charge.ShipmentId equals shipment.Id
            where orderIds.Contains(shipment.OrderId) && fee.Charge.Kind == "OUTBOUND"
            select new { shipment.OrderId, fee.ActualInvoice }).ToArrayAsync(ct);
        foreach (var b in budgets) {
            var voucher = vouchers[b.VoucherId]; var uses = usages.Where(u => u.VoucherId == b.VoucherId).ToArray();
            var kind = voucher.DiscountType == "SHIPPING" ? "PLATFORM_SHIPPING_COST" : "PLATFORM_VOUCHER_COST";
            var used = 0; decimal pending = 0;
            foreach (var use in uses) {
                var allocations = applications.Where(a => a.VoucherId == use.VoucherId && (a.OrderId == use.OrderId || use.GroupId != null && a.GroupId == use.GroupId)).ToArray();
                // Old records may predate per-child allocation rows.
                if (allocations.Length == 0) allocations = [use];
                var live = allocations.Where(a => !a.Terminal).ToArray();
                if (live.Length == 0) continue;
                used++;
                foreach (var allocation in live) {
                    var confirmed = invoices.Where(i => i.OrderId == allocation.OrderId).ToArray();
                    // A confirmed zero invoice is a final result too.
                    if (kind == "PLATFORM_SHIPPING_COST" && confirmed.Length > 0 && confirmed.All(i => i.ActualInvoice)) continue;
                    var recognized = realized.Where(e => e.OrderId == allocation.OrderId && e.Type == kind).Sum(e => e.Amount);
                    pending += Math.Max(0, allocation.Discount - recognized);
                }
            }
            var active = voucher.StoreId == null && (voucher.Status is "ACTIVE" or "MEMBER_OFFER") && voucher.ExpiresAt > DateTimeOffset.UtcNow;
            var required = PlatformWalletRules.RequiredVoucherHold(b.UnitAmount, b.Capacity, used, pending, active);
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
