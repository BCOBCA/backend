using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PlatformWalletService
{
    private async Task<decimal> CashBacking(CancellationToken ct)
    {
        var manual = await store.Set<PlatformWalletEntry>().SumAsync(e => e.CashDelta,ct);
        var received = await store.Set<PlatformWalletCashReceipt>().SumAsync(e => e.Amount,ct);
        var costs = await Economics().Where(e => e.Category == "COST" && e.Amount > 0).SumAsync(e => e.Amount,ct);
        var reversals = await Economics().Where(e => e.Category == "REVENUE" && e.Amount < 0).SumAsync(e => e.Amount,ct);
        return manual + received - costs + reversals;
    }

    public async Task ReverseEntryAsync(Guid actor,Guid id,string reason,CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5 || reason.Length > 1000) throw new BusinessException("Nhập lý do điều chỉnh từ 5 đến 1.000 ký tự.");
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(actor,ct); await Lock(ct);
        var entry = await store.Set<PlatformWalletEntry>().SingleOrDefaultAsync(e => e.Id == id,ct) ?? throw new BusinessException("Không tìm thấy giao dịch.",404);
        if (entry.Type is not ("TOPUP" or "WITHDRAW" or "EXPENSE") || entry.ReversalOfEntryId != null || !await store.Set<PlatformWalletRequest>().AnyAsync(r => r.Id == entry.SourceId && r.Status == "CONFIRMED",ct)) throw new BusinessException("Chỉ đảo giao dịch thủ công đã xác nhận.",409);
        if (await store.Set<PlatformWalletEntry>().AnyAsync(e => e.ReversalOfEntryId == id,ct)) throw new BusinessException("Giao dịch đã được đảo.",409);
        await SynchronizeBudgets(actor,ct); await store.SaveChangesAsync(ct);
        if (entry.CashDelta > 0)
        {
            var balance = await Balances(ct);
            if (entry.CashDelta > Math.Min(balance.Total,await CashBacking(ct)) - balance.Held) throw new BusinessException("Không đủ tiền chưa cam kết để đảo khoản nạp.",409);
        }
        store.Set<PlatformWalletEntry>().Add(new() { ReversalOfEntryId = id,ActorAccountId = actor,Type = "REVERSAL",Reference = "manual-reversal:" + id,Description = reason.Trim(),SourceId = entry.SourceId,CashDelta = -entry.CashDelta });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task RecordCashReceiptAsync(Guid actor,PlatformWalletCashInput input,CancellationToken ct)
    {
        PlatformWalletRules.Amount(input.Amount);
        if (input.Kind is not ("FEE" or "COST_RECOVERY") || string.IsNullOrWhiteSpace(input.SourceReference) || input.SourceReference.Length > 180 || string.IsNullOrWhiteSpace(input.BankReference) || input.BankReference.Length > 150) throw new BusinessException("Cần nguồn thu và mã ngân hàng hợp lệ.");
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(actor,ct); await Lock(ct);
        var reference = input.BankReference.Trim();
        if (await store.Set<PlatformWalletRequest>().AnyAsync(r => r.Status == "CONFIRMED" && r.TransferReference == reference,ct) || await store.Set<PlatformWalletCashReceipt>().AnyAsync(r => r.BankReference == reference,ct)) throw new BusinessException("Mã ngân hàng đã ghi nhận.",409);
        var source = await Economics().Where(e => e.Reference == input.SourceReference).ToArrayAsync(ct);
        var cap = input.Kind == "FEE" ? source.Where(e => e.Category == "REVENUE" && e.Amount > 0).Sum(e => e.Amount) : -source.Where(e => e.Category == "COST" && e.Amount < 0).Sum(e => e.Amount);
        var received = await store.Set<PlatformWalletCashReceipt>().Where(r => r.Kind == input.Kind && r.SourceReference == input.SourceReference).SumAsync(r => r.Amount,ct);
        if (input.Amount > cap - received) throw new BusinessException("Tiền nhận vượt nguồn phí/chi phí đã được xác minh.",409);
        store.Set<PlatformWalletCashReceipt>().Add(new() { Kind = input.Kind,SourceReference = input.SourceReference,Amount = input.Amount,BankReference = reference,ActorAccountId = actor });
        store.Set<AuditLog>().Add(new() { AccountId = actor,Action = "PLATFORM_WALLET_CASH_RECEIPT",EntityType = "PlatformWallet",EntityId = PlatformWallet.SingletonId });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task FundAffiliateAsync(Guid actor,AffiliateSponsorship program,CancellationToken ct)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("Affiliate funding requires a transaction.");
        await RequireAdmin(actor,ct); await Lock(ct); await SynchronizeBudgets(actor,ct,program.Id); await store.SaveChangesAsync(ct);
        var reserve = await store.Set<PlatformWalletReserve>().SingleOrDefaultAsync(r => r.Kind == "AFFILIATE" && r.SourceId == program.Id,ct);
        var desired = program.Status == "ACTIVE" && program.EndsAt > DateTimeOffset.UtcNow ? program.Budget - program.SettledAmount : program.CommittedAmount;
        var current = reserve?.IsFunded == true ? reserve.HeldAmount : program.CommittedAmount;
        var balance = await Balances(ct);
        if (desired > current && desired - current > Math.Min(balance.Total,await CashBacking(ct)) - balance.Held) throw new BusinessException("Không đủ tiền tài trợ chương trình affiliate.",409);
        if (reserve == null) { reserve = new() { Kind = "AFFILIATE",SourceId = program.Id }; store.Set<PlatformWalletReserve>().Add(reserve); }
        var delta = desired - (reserve.IsFunded ? reserve.HeldAmount : 0);
        reserve.HeldAmount = desired; reserve.IsFunded = true; reserve.UpdatedAt = DateTimeOffset.UtcNow;
        if (delta != 0) Entry(actor,delta > 0 ? "HOLD" : "RELEASE","affiliate-fund:" + Guid.NewGuid(),program.Name,program.Id,held:delta);
    }

    private async Task SynchronizeReserves(Guid actor,CancellationToken ct,Guid? skipAffiliate)
    {
        var shipping = await ShippingHolds().ToArrayAsync(ct);
        var journal = await store.Set<PlatformWalletReserve>().Where(r => r.Kind == "SHIPPING").ToDictionaryAsync(r => r.SourceId,ct);
        foreach (var source in shipping)
        {
            if (!journal.TryGetValue(source.Id,out var reserve)) { reserve = new() { Kind = "SHIPPING",SourceId = source.Id,IsFunded = true }; journal.Add(source.Id,reserve); store.Set<PlatformWalletReserve>().Add(reserve); }
            var delta = source.Amount - reserve.HeldAmount;
            if (delta == 0) continue;
            reserve.HeldAmount = source.Amount; reserve.UpdatedAt = DateTimeOffset.UtcNow;
            Entry(actor,delta > 0 ? "HOLD" : "RELEASE","shipping-sync:" + Guid.NewGuid(),source.Reference,source.Id,held:delta);
        }
        var activeIds = shipping.Select(s => s.Id).ToHashSet();
        foreach (var reserve in journal.Values.Where(r => !activeIds.Contains(r.SourceId) && r.HeldAmount > 0))
        {
            Entry(actor,"RELEASE","shipping-release:" + Guid.NewGuid(),"Đối soát tạm giữ vận chuyển",reserve.SourceId,held:-reserve.HeldAmount);
            reserve.HeldAmount = 0; reserve.UpdatedAt = DateTimeOffset.UtcNow;
        }
        var funded = await (from reserve in store.Set<PlatformWalletReserve>() join program in store.Set<AffiliateSponsorship>() on reserve.SourceId equals program.Id where reserve.Kind == "AFFILIATE" && reserve.IsFunded && (skipAffiliate == null || reserve.SourceId != skipAffiliate) select new { Reserve = reserve,Program = program }).ToArrayAsync(ct);
        foreach (var item in funded)
        {
            var desired = item.Program.Status == "ACTIVE" && item.Program.EndsAt > DateTimeOffset.UtcNow ? item.Program.Budget - item.Program.SettledAmount : item.Program.CommittedAmount;
            var delta = Math.Max(0,desired) - item.Reserve.HeldAmount;
            if (delta == 0) continue;
            item.Reserve.HeldAmount += delta; item.Reserve.UpdatedAt = DateTimeOffset.UtcNow;
            Entry(actor,delta > 0 ? "HOLD" : "RELEASE","affiliate-sync:" + Guid.NewGuid(),item.Program.Name,item.Program.Id,held:delta);
        }
    }

    public async Task FundLegacyAsync(Guid actor,string kind,Guid id,CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(actor,ct);
        if (kind == "AFFILIATE") await FundAffiliateAsync(actor,await store.Set<AffiliateSponsorship>().SingleOrDefaultAsync(s => s.Id == id,ct) ?? throw new BusinessException("Không tìm thấy chương trình.",404),ct);
        else if (kind == "VOUCHER")
        {
            if (await store.Set<PlatformVoucherBudget>().AnyAsync(b => b.VoucherId == id,ct)) throw new BusinessException("Voucher đã được cấp ngân sách.",409);
            var voucher = await store.Set<Voucher>().SingleOrDefaultAsync(v => v.Id == id && v.StoreId == null,ct) ?? throw new BusinessException("Không tìm thấy voucher sàn.",404);
            await ReserveVoucherAsync(actor,voucher,ct); await store.SaveChangesAsync(ct); await SynchronizeBudgets(actor,ct);
        }
        else throw new BusinessException("Loại cấp ngân sách không hợp lệ.");
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
