using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace BCOBCA.BLL.Services;

public sealed partial class FinanceService
{
    private static void RequireWithdrawalOperator(AffiliateWithdrawal withdrawal, Guid accountId)
    {
        if (withdrawal.Status == "APPROVED" && withdrawal.ConfirmedByAccountId != accountId)
            throw new BusinessException(withdrawal.ConfirmedByAccountId == null
                ? "Yêu cầu cũ chưa xác định người phụ trách chuyển tiền. Cần đối soát trước khi nhận xử lý."
                : "Yêu cầu đang do quản trị viên đã xác nhận phụ trách chuyển tiền. Không thể xử lý đồng thời từ tài khoản khác.", 409);
    }

    public async Task SaveWithdrawalProofAsync(Guid accountId, Guid id, WithdrawalProofRequest input, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(accountId, ct);
        var withdrawal = await store.Set<AffiliateWithdrawal>().SingleOrDefaultAsync(w => w.Id == id && w.UserWalletId != null, ct) ?? throw new BusinessException("Không tìm thấy yêu cầu rút tiền.", 404);
        if (withdrawal.Status != "APPROVED") throw new BusinessException("Chỉ tải chứng từ cho yêu cầu đã xác nhận, chưa hoàn thành.", 409);
        RequireWithdrawalOperator(withdrawal, accountId);
        if (string.IsNullOrWhiteSpace(input.ImageBase64) || input.ImageBase64.Length > 6990508) throw new BusinessException("Ảnh chứng từ không được trống hoặc vượt quá 5 MB.", 400);
        byte[] bytes;
        try { bytes = Convert.FromBase64String(input.ImageBase64); } catch (FormatException) { throw new BusinessException("Ảnh chứng từ không hợp lệ."); }
        if (bytes.Length is < 32 or > 5242880) throw new BusinessException("Ảnh chứng từ phải từ 32 byte đến 5 MB.");
        var mime = bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? "image/png"
            : bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 }) ? "image/jpeg"
            : bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8) ? "image/webp" : "";
        if (mime == "" || input.ContentType != mime) throw new BusinessException("Chỉ nhận ảnh chứng từ PNG, JPEG hoặc WebP hợp lệ.");
        var savedAt = DateTimeOffset.UtcNow;
        withdrawal.BankConfirmedAt ??= withdrawal.ProofUploadedAt ?? savedAt;
        withdrawal.ProofImage = bytes; withdrawal.ProofContentType = mime; withdrawal.ProofUploadedAt = savedAt; withdrawal.ProofUploadedByAccountId = accountId;
        Audit(accountId, "WITHDRAWAL_PROOF_UPLOADED", "AffiliateWithdrawal", id);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<WithdrawalProofDto> WithdrawalProofAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        await RequireAdmin(accountId, ct);
        var proof = await store.Set<AffiliateWithdrawal>().AsNoTracking().Where(w => w.Id == id && w.UserWalletId != null)
            .Select(w => new { w.ProofImage, w.ProofContentType, w.ProofUploadedAt, w.BankConfirmedAt }).SingleOrDefaultAsync(ct);
        if (proof?.ProofImage == null || proof.ProofUploadedAt == null) throw new BusinessException("Chưa có ảnh chứng từ.", 404);
        Audit(accountId, "VIEW_WITHDRAWAL_PROOF", "AffiliateWithdrawal", id); await store.SaveChangesAsync(ct);
        return new(Convert.ToBase64String(proof.ProofImage), proof.ProofContentType, proof.ProofUploadedAt.Value, proof.BankConfirmedAt ?? proof.ProofUploadedAt);
    }
    private async Task NotifyWithdrawalAsync(AffiliateWithdrawal withdrawal, CancellationToken ct)
    {
        if (withdrawal.UserWalletId is not { } walletId) return;
        var user = await store.Set<UserWallet>().Where(w => w.Id == walletId).Select(w => w.UserId).SingleAsync(ct);
        var title = withdrawal.Status switch { "APPROVED" => "Yêu cầu rút tiền đã được xác nhận", "PAID" => "Yêu cầu rút tiền đã hoàn thành", _ => "Yêu cầu rút tiền bị từ chối" };
        var culture = CultureInfo.GetCultureInfo("vi-VN");
        var body = withdrawal.Status switch { "APPROVED" => "Admin đang xử lý chuyển khoản cho yêu cầu của bạn.", "PAID" => $"Đã chuyển {withdrawal.NetAmount.ToString("N0", culture)} VNĐ vào tài khoản ngân hàng của bạn.", _ => $"Lý do: {withdrawal.RejectionReason.TrimEnd('.')}. Số tiền {withdrawal.Amount.ToString("N0", culture)} VNĐ đã được trả lại ví người dùng." };
        await UserNotifications.AddAsync(store, user, "USER_WITHDRAWAL_" + withdrawal.Status, title, body, "UserWithdrawal", withdrawal.Id, ct);
    }
}
