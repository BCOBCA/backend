using System.Text.RegularExpressions;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PlatformWalletService
{
    public async Task SaveBankAsync(Guid actor, PlatformWalletBank input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.BankName) || input.BankName.Length > 150 || string.IsNullOrWhiteSpace(input.AccountHolder) || input.AccountHolder.Length > 150
            || input.AccountNumber is null || !Regex.IsMatch(input.AccountNumber, "^[0-9]{6,30}$")) throw new BusinessException("Nhập ngân hàng, chủ tài khoản và số tài khoản từ 6–30 chữ số.");
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(actor, ct); var wallet = await Lock(ct);
        wallet.BankName = input.BankName.Trim(); wallet.AccountNumber = input.AccountNumber; wallet.AccountHolder = input.AccountHolder.Trim();
        store.Set<AuditLog>().Add(new() { AccountId = actor, Action = "PLATFORM_WALLET_BANK_UPDATED", EntityType = "PlatformWallet", EntityId = wallet.Id });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task<PlatformWalletRequestDto> CreateRequestAsync(Guid actor, PlatformWalletCommand input, CancellationToken ct)
    {
        PlatformWalletRules.Amount(input.Amount);
        if (input.CommandId == Guid.Empty || input.Kind is not ("TOPUP" or "WITHDRAW" or "EXPENSE") || string.IsNullOrWhiteSpace(input.Note) || input.Note.Length > 1000)
            throw new BusinessException("Loại giao dịch, mã yêu cầu hoặc nội dung không hợp lệ.");
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(actor, ct); var wallet = await Lock(ct);
        var existing = await store.Set<PlatformWalletRequest>().SingleOrDefaultAsync(r => r.Id == input.CommandId, ct);
        if (existing is not null) {
            if (existing.Kind != input.Kind || existing.Amount != input.Amount || existing.Note != input.Note.Trim()) throw new BusinessException("Mã yêu cầu đã được dùng với nội dung khác.", 409);
            return MapRequest(existing);
        }
        await SynchronizeBudgets(actor, ct); await store.SaveChangesAsync(ct);
        if (input.Kind != "TOPUP") {
            var balance = await Balances(ct);
            if (input.Amount > balance.Total - balance.Held) throw new BusinessException("Số dư khả dụng không đủ.", 409);
            if (input.Amount > await CashBacking(ct) - balance.Held) throw new BusinessException("Chưa đủ tiền đã đối chiếu ngân hàng để chi/rút. Cần xác nhận khoản thực nhận.",409);
            if (input.Kind == "WITHDRAW" && string.IsNullOrEmpty(wallet.AccountNumber)) throw new BusinessException("Thiết lập tài khoản ngân hàng trước khi tạo yêu cầu rút.");
        }
        var request = new PlatformWalletRequest { Id = input.CommandId, Kind = input.Kind, Amount = input.Amount, Note = input.Note.Trim(), ActorAccountId = actor,
            BankName = input.Kind == "EXPENSE" ? "" : wallet.BankName, AccountNumber = input.Kind == "EXPENSE" ? "" : wallet.AccountNumber, AccountHolder = input.Kind == "EXPENSE" ? "" : wallet.AccountHolder };
        store.Set<PlatformWalletRequest>().Add(request);
        if (input.Kind != "TOPUP") Entry(actor, "HOLD", $"request-hold:{request.Id}", input.Note.Trim(), request.Id, held: input.Amount);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return MapRequest(request);
    }

    public async Task<PlatformWalletRequestDto> ConfirmAsync(Guid actor, Guid id, string reference, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 150) throw new BusinessException("Nhập mã giao dịch ngân hàng thực tế, tối đa 150 ký tự.");
        reference = reference.Trim();
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(actor, ct); await Lock(ct);
        var request = await store.Set<PlatformWalletRequest>().SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new BusinessException("Không tìm thấy yêu cầu.", 404);
        if (request.Status == "CONFIRMED") {
            if (request.TransferReference != reference) throw new BusinessException("Yêu cầu đã được xác nhận với mã giao dịch khác.", 409);
            return MapRequest(request);
        }
        if (request.Status != "PENDING") throw new BusinessException("Yêu cầu đã đóng.", 409);
        if (await store.Set<PlatformWalletRequest>().AnyAsync(r => r.Status == "CONFIRMED" && r.TransferReference == reference, ct)) throw new BusinessException("Mã giao dịch ngân hàng đã được ghi nhận.", 409);
        if (await store.Set<PlatformWalletCashReceipt>().AnyAsync(r => r.BankReference == reference,ct)) throw new BusinessException("Mã ngân hàng đã ghi nhận thực thu.",409);
        request.Status = "CONFIRMED"; request.CompletedAt = DateTimeOffset.UtcNow; request.TransferReference = reference;
        Entry(actor, request.Kind, $"request-confirm:{id}", request.Note + " · " + reference, id,
            cash: request.Kind == "TOPUP" ? request.Amount : -request.Amount, held: request.Kind == "TOPUP" ? 0 : -request.Amount);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return MapRequest(request);
    }

    public async Task CancelAsync(Guid actor, Guid id, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(actor, ct); await Lock(ct);
        var request = await store.Set<PlatformWalletRequest>().SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new BusinessException("Không tìm thấy yêu cầu.", 404);
        if (request.Status == "CANCELLED") return;
        if (request.Status != "PENDING") throw new BusinessException("Không thể hủy giao dịch đã xác nhận.", 409);
        request.Status = "CANCELLED"; request.CompletedAt = DateTimeOffset.UtcNow;
        if (request.Kind != "TOPUP") Entry(actor, "RELEASE", $"request-cancel:{id}", "Hủy yêu cầu · " + request.Note, id, held: -request.Amount);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
