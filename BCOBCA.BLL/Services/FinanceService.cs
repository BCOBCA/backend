using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class FinanceService(ICommerceStore store, IConfiguration config) : IFinanceService
{
    private async Task<AffiliateWallet> Wallet(Guid userId, CancellationToken ct) => await (from p in store.Set<AffiliateProfile>() join w in store.Set<AffiliateWallet>() on p.Id equals w.AffiliateProfileId where p.UserId == userId && p.Status == "ACTIVE" select w).SingleOrDefaultAsync(ct) ?? throw new BusinessException("Affiliate chưa hoạt động", 409);
    private async Task RequireAdmin(Guid accountId, CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(x => x.Id == accountId && x.Status == 1 && (x.Role == "Admin" || x.Role == "SuperAdmin"), ct)) throw new BusinessException("Không có quyền quản trị tài chính", 403);
    }
    private void Ledger(AffiliateWallet wallet, string type, decimal amount, decimal balance, string referenceType, Guid id)
        => WalletLedger.Entry(store, wallet, type, amount, balance, referenceType, id);
    private void Audit(Guid accountId, string action, string entity, Guid id)
        => store.Set<AuditLog>().Add(new AuditLog { AccountId = accountId, Action = action, EntityType = entity, EntityId = id, CreatedAt = DateTimeOffset.UtcNow });
    private static async Task<PageResult<T>> Page<T>(IQueryable<T> source, CatalogQuery query, CancellationToken ct)
    {
        var (page, size) = CatalogService.Paging(query);
        return new(await source.Skip((page - 1) * size).Take(size).ToListAsync(ct), page, size, await source.CountAsync(ct));
    }

    public async Task AccrueOrderAsync(Guid orderId, CancellationToken ct)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("Order accrual requires the order transaction.");
        var order = await store.Set<Order>().SingleAsync(x => x.Id == orderId, ct);
        if (order.Status is not ("DELIVERED" or "COMPLETED") || order.PaymentStatus is not("PAID" or "PARTIALLY_REFUNDED")) throw new BusinessException("Chỉ tích lũy cho đơn đã giao và đã thu tiền", 409);
        if(!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.OrderId==orderId,ct))
        {
            var cod=await store.Set<Payment>().AnyAsync(p=>p.OrderId==orderId&&p.PaymentMethod=="COD",ct);
            await FlagAccrualReviewAsync(order,cod?"COD_COLLECTION":"PAYMENT_EVIDENCE",ct);return;
        }
        var originalFeeRate = order.PlatformFeeRateSnapshot;
        if (originalFeeRate == null)
        {
            await FlagAccrualReviewAsync(order,"MISSING_FEE",ct);return;
        }
        if(await PlatformFeeRules.ProvisionalFundingOrderIds(store).ContainsAsync(order.Id,ct))
        { await FlagAccrualReviewAsync(order,"VOUCHER_FUNDING",ct);return; }
        await AccrueAffiliateAsync(order,ct);
        var membership = await store.Set<UserMembership>().SingleAsync(x => x.UserId == order.UserId, ct);
        if (await store.Set<PointTransaction>().AnyAsync(x => x.MembershipId == membership.Id && x.Type == "ORDER_EARN" && x.ReferenceId == orderId, ct))
        {
            if (await store.Set<SellerOrder>().AnyAsync(seller => seller.OrderId == orderId && !store.Set<SellerSettlement>().Any(s => s.SellerOrderId == seller.Id), ct))
            { await FlagAccrualReviewAsync(order,"INCOMPLETE_ACCRUAL",ct); }
            return;
        }
        if (await store.Set<SellerSettlement>().AnyAsync(s => store.Set<SellerOrder>().Any(seller => seller.Id == s.SellerOrderId && seller.OrderId == orderId), ct))
        { await FlagAccrualReviewAsync(order,"INCOMPLETE_ACCRUAL",ct);return; }
        if(order.PaymentStatus=="PARTIALLY_REFUNDED")
        { await FlagAccrualReviewAsync(order,"INCOMPLETE_ACCRUAL",ct);return; }
        var spend = order.Subtotal - order.DiscountAmount;
        var spendPerPoint = config.GetValue<decimal>("Membership:SpendPerPoint");
        if (spendPerPoint < 0) throw new InvalidOperationException("Membership spend-per-point must not be negative.");
        var points = spendPerPoint > 0 ? checked((long)decimal.Floor(spend / spendPerPoint)) : 0;
        RewardLedger.Earn(store, membership, points, "ORDER_EARN", "Order", orderId, "Tích lũy đơn " + order.OrderCode);
        membership.TotalQualifiedSpend += spend;
        await LoyaltyQueries.RefreshMembershipAsync(store, membership, ct);
        var referredBy = await store.Set<User>().Where(x => x.Id == order.UserId).Select(x => x.ReferredByUserId).SingleAsync(ct);
        if (referredBy is not null && !await store.Set<ReferralPeriod>().AnyAsync(p => p.PublishedAt != null && p.PublishedAt <= DateTimeOffset.UtcNow && p.StartsAt <= DateTimeOffset.UtcNow, ct))
        {
            var referral = await store.Set<AffiliateReferral>().SingleOrDefaultAsync(x => x.ReferredUserId == order.UserId, ct);
            if (referral is not null) { referral.Status = "QUALIFIED"; referral.QualifiedAt ??= DateTimeOffset.UtcNow; }
        }
        var feeRate = originalFeeRate.Value;
        PlatformFeeRules.Validate(feeRate);
        foreach (var sellerOrder in await store.Set<SellerOrder>().Where(x => x.OrderId == orderId).ToListAsync(ct))
        {
            var gross = sellerOrder.TotalAmount+sellerOrder.PlatformVoucherSubsidy;
            var fee = decimal.Round(gross * feeRate, 2, MidpointRounding.AwayFromZero);
            var affiliate = await store.Set<OrderItem>().Where(i => i.OrderId == orderId && i.BrandId == sellerOrder.BrandId && i.StoreId == sellerOrder.StoreId && i.AffiliatePolicyVersion == AffiliateV2Rules.Policy).SumAsync(i => i.AffiliateShopAmountSnapshot, ct);
            store.Set<SellerSettlement>().Add(new SellerSettlement { BrandId = sellerOrder.BrandId, StoreId = sellerOrder.StoreId, SellerOrderId = sellerOrder.Id, GrossAmount = gross, FeeAmount = fee, ShopAffiliateAmount = affiliate, NetAmount = gross-fee-affiliate,PlatformVoucherSubsidy = sellerOrder.PlatformVoucherSubsidy, Status = "PENDING", CreatedAt = DateTimeOffset.UtcNow });
        }
        await store.SaveChangesAsync(ct);
    }

    private BankDetailsDto Decrypt(string value) => BankDataProtection.Decrypt(config, value);
    public Task<Guid> WithdrawAsync(Guid userId, string idempotencyKey, WithdrawalRequest input, CancellationToken ct)
        => new UserWalletService(store, config).WithdrawAsync(userId, idempotencyKey, input, ct);

    public async Task<PageResult<WithdrawalDto>> WithdrawalsAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all")
    {
        var wallet = await Wallet(userId, ct);
        var range = WalletHistoryFilters.Range(period, DateTimeOffset.UtcNow);
        var search = WalletHistoryFilters.Search(query.Search);
        var source = store.Set<AffiliateWithdrawal>().AsNoTracking().Where(x => x.WalletId == wallet.Id);
        if (range.Start is { } start) source = source.Where(x => x.RequestedAt >= start);
        if (range.End is { } end) source = source.Where(x => x.RequestedAt < end);
        if (!string.IsNullOrWhiteSpace(query.Status) && query.Status != "all")
        {
            if (query.Status is not ("PENDING" or "APPROVED" or "PAID" or "REJECTED")) throw new BusinessException("Trạng thái rút tiền không hợp lệ");
            source = source.Where(x => x.Status == query.Status);
        }
        if (search != "") source = source.Where(x => x.Id.ToString().Contains(search) || x.TransactionReference.ToLower().Contains(search) || x.BankName.ToLower().Contains(search) || x.AccountNumber.Contains(search));
        return await Page(source.OrderByDescending(x => x.RequestedAt).ThenBy(x => x.Id)
            .Select(x => new WithdrawalDto(x.Id, x.Amount, x.BankName, x.AccountNumber, x.AccountHolder, x.Status, x.TransactionReference, x.RequestedAt, x.ProcessedAt, x.FeeAmount, x.NetAmount,
                store.Set<AffiliateWalletTransaction>().Where(t => t.WalletId == wallet.Id && t.ReferenceType == "Withdrawal" && t.ReferenceId == x.Id && t.Type == "DEBIT").OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).Select(t => (decimal?)t.BalanceAfter).FirstOrDefault())), query, ct);
    }
    public async Task<PageResult<WalletTransactionDto>> TransactionsAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all", string transactionType = "all")
    {
        var wallet = await Wallet(userId, ct);
        var range = WalletHistoryFilters.Range(period, DateTimeOffset.UtcNow);
        var search = WalletHistoryFilters.Search(query.Search);
        var transactions = store.Set<AffiliateWalletTransaction>().AsNoTracking().Where(x => x.WalletId == wallet.Id);
        if (range.Start is { } start) transactions = transactions.Where(x => x.CreatedAt >= start);
        if (range.End is { } end) transactions = transactions.Where(x => x.CreatedAt < end);
        transactions = transactionType switch {
            "all" => transactions,
            "commission" => transactions.Where(x => x.ReferenceType == "Commission"),
            "withdrawal" => transactions.Where(x => x.ReferenceType == "Withdrawal"),
            "refund" => transactions.Where(x => x.ReferenceType == "Refund"),
            "other" => transactions.Where(x => x.ReferenceType != "Commission" && x.ReferenceType != "Withdrawal" && x.ReferenceType != "Refund"),
            _ => throw new BusinessException("Loại giao dịch không hợp lệ")
        };
        var source = from entry in transactions
            join commission in store.Set<AffiliateCommission>().Where(c => c.AffiliateProfileId == wallet.AffiliateProfileId) on entry.ReferenceId equals commission.Id into commissions from commission in commissions.DefaultIfEmpty()
            join item in store.Set<OrderItem>() on commission.OrderItemId equals item.Id into items from item in items.DefaultIfEmpty()
            join order in store.Set<Order>() on item.OrderId equals order.Id into orders from order in orders.DefaultIfEmpty()
            select new { Entry = entry, OrderCode = entry.ReferenceType == "Commission" && order != null ? order.OrderCode : "", Status = entry.ReferenceType == "Commission" && commission != null ? commission.Status : "POSTED" };
        if (search != "") source = source.Where(x => x.Entry.Id.ToString().Contains(search) || x.Entry.ReferenceId.ToString().Contains(search) || x.OrderCode.ToLower().Contains(search));
        return await Page(source.OrderByDescending(x => x.Entry.CreatedAt).ThenBy(x => x.Entry.Id)
            .Select(x => new WalletTransactionDto(x.Entry.Id, x.Entry.Type, x.Entry.Amount, x.Entry.BalanceAfter, x.Entry.ReferenceType, x.Entry.ReferenceId, x.Entry.CreatedAt, x.OrderCode, x.Status)), query, ct);
    }
    public async Task<PageResult<CommissionDto>> CommissionsAsync(Guid userId, CatalogQuery query, CancellationToken ct)
    {
        var profileId = await store.Set<AffiliateProfile>().Where(x => x.UserId == userId).Select(x => x.Id).SingleAsync(ct);
        return await Page((from commission in store.Set<AffiliateCommission>().AsNoTracking() join item in store.Set<OrderItem>() on commission.OrderItemId equals item.Id join order in store.Set<Order>() on item.OrderId equals order.Id
            where commission.AffiliateProfileId == profileId orderby commission.CreatedAt descending, commission.Id
            select new CommissionDto(commission.Id, commission.OrderItemId, commission.BaseAmount, commission.CommissionRate, commission.CommissionAmount, commission.Status, commission.CreatedAt, commission.ApprovedAt, order.Id, order.OrderCode, item.ProductId, item.ProductName, commission.RankName, commission.Rank, commission.PaidAmount, commission.ShopCommissionAmount, commission.PlatformCommissionAmount, commission.ReversedShopAmount, commission.ReversedPlatformAmount, commission.PolicyVersion)), query, ct);
    }
    public async Task<LeaderboardPageDto> LeaderboardAsync(CatalogQuery query, CancellationToken ct, string period = "all", Guid? userId = null)
    {
        var range = LeaderboardPeriods.Range(period, DateTimeOffset.UtcNow);
        var (page, size) = CatalogService.Paging(query);
        var ranks = await LoyaltyQueries.AffiliateRanksAsync(store, ct);
        var qualified = store.Set<AffiliateReferral>().Where(r => store.Set<Order>().Any(o => o.UserId == r.ReferredUserId && o.Status == "COMPLETED" && o.PaymentStatus == "PAID"));
        var source = from p in store.Set<AffiliateProfile>().AsNoTracking() join u in store.Set<User>() on p.UserId equals u.Id where p.Status == "ACTIVE"
            select new { p.Id, UserId = u.Id, u.AvatarUrl, DisplayName = u.Nickname == "" ? "Thành viên " + p.AffiliateCode.Substring(0, 6) : u.Nickname,
                Total = qualified.Count(r => r.ReferrerUserId == u.Id),
                Count = qualified.Count(r => r.ReferrerUserId == u.Id && (range.Start == null || r.QualifiedAt >= range.Start && r.QualifiedAt < range.End)) };
        var items = await source.OrderByDescending(x => x.Count).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        LeaderboardDto Entry(Guid id, string name, string avatar, int count, int total, int position, bool mine)
        {
            var tier = AffiliateRankRules.Calculate(total, ranks);
            return new(id, name, count, position, tier.Name, tier.CommissionRate, avatar, tier.Rank, mine);
        }
        LeaderboardDto? myEntry = null;
        if (userId is not null)
        {
            var mine = await source.SingleOrDefaultAsync(x => x.UserId == userId, ct);
            if (mine is not null)
            {
                var position = 1 + await source.CountAsync(x => x.Count > mine.Count || x.Count == mine.Count && string.Compare(x.Id.ToString(), mine.Id.ToString()) < 0, ct);
                myEntry = Entry(mine.Id, mine.DisplayName, mine.AvatarUrl, mine.Count, mine.Total, position, true);
            }
        }
        return new(items.Select((x, i) => Entry(x.Id, x.DisplayName, x.AvatarUrl, x.Count, x.Total, (page - 1) * size + i + 1, x.UserId == userId)).ToArray(), page, size, await source.CountAsync(ct), period, myEntry);
    }

    public async Task ApproveCommissionAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(accountId, ct);
        var commission = await store.Set<AffiliateCommission>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new BusinessException("Không tìm thấy hoa hồng", 404);
        if (commission.Status is "APPROVED" or "PAID") return;
        var candidate=await ReleaseCandidates(DateTimeOffset.UtcNow).SingleOrDefaultAsync(c=>c.Id==id,ct)
            ??throw new BusinessException("Hoa hồng đang chờ đủ 7 ngày hợp lệ hoặc còn vướng đối soát, hoàn trả, khiếu nại.",409);
        await ReleaseCommissionAsync(candidate,accountId,ct);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task SetWithdrawalStatusAsync(Guid accountId, Guid id, WithdrawalStatusRequest input, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(accountId, ct);
        var withdrawal = await store.Set<AffiliateWithdrawal>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new BusinessException("Không tìm thấy yêu cầu rút tiền", 404);
        RequireWithdrawalOperator(withdrawal, accountId);
        if (withdrawal.Status == input.Status)
        {
            if (input.Status == "PAID" && withdrawal.TransactionReference != input.TransactionReference)
                throw new BusinessException("Mã giao dịch không khớp", 409);
            return;
        }
        if (input.Status == "APPROVED" && withdrawal.Status == "PENDING")
        {
            if (withdrawal.UserWalletId is { } approvalWalletId)
            {
                var wallet = await store.Set<UserWallet>().SingleAsync(w => w.Id == approvalWalletId, ct);
                if (wallet.AvailableBalance < await UserWalletLedger.AffiliateDebtAsync(store, wallet.UserId, ct))
                    throw new BusinessException("Cần đối soát hoa hồng bị thu hồi trước khi bắt đầu chuyển tiền.", 409);
            }
            else if ((await store.Set<AffiliateWallet>().SingleAsync(w => w.Id == withdrawal.WalletId, ct)).DebtBalance > 0)
                throw new BusinessException("Cần đối soát hoa hồng bị thu hồi trước khi bắt đầu chuyển tiền.", 409);
            withdrawal.Status = "APPROVED"; withdrawal.ConfirmedAt = DateTimeOffset.UtcNow; withdrawal.ConfirmedByAccountId = accountId;
        }
        else if (input.Status == "PAID" && withdrawal.Status == "APPROVED")
        {
            if (withdrawal.UserWalletId != null)
            {
                if (withdrawal.ProofImage is not { Length: > 0 } || withdrawal.ProofUploadedAt == null) throw new BusinessException("Cần tải ảnh chuyển khoản thành công trước khi hoàn thành.");
                if (string.IsNullOrWhiteSpace(input.TransactionReference) || input.TransactionReference.Length > 150) throw new BusinessException("Cần mã xác nhận chuyển tiền thực tế.");
            }
            else
            {
                var payoutWallet = await store.Set<AffiliateWallet>().SingleAsync(x => x.Id == withdrawal.WalletId, ct);
                if (string.IsNullOrWhiteSpace(input.TransactionReference) || input.TransactionReference.Length > 150) throw new BusinessException("Cần mã xác nhận chuyển tiền thực tế");
                var remaining = withdrawal.Amount;
                foreach (var commission in await store.Set<AffiliateCommission>().Where(x => x.AffiliateProfileId == payoutWallet.AffiliateProfileId && x.Status == "APPROVED" && x.PaidAmount < x.CommissionAmount).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct))
                {
                    var recovered=-(await store.Set<AffiliateWalletTransaction>().Where(t=>t.WalletId==payoutWallet.Id&&t.ReferenceType=="Commission"&&t.ReferenceId==commission.Id&&t.Type=="RECOVERY_DEBIT").SumAsync(t=>t.Amount,ct));
                    var payable=Math.Max(0,commission.CommissionAmount-commission.ReversedAmount-recovered);
                    var portion = Math.Min(remaining, Math.Max(0,payable-commission.PaidAmount));
                    commission.PaidAmount += portion; remaining -= portion;
                    if (portion>0&&commission.PaidAmount>=payable) commission.Status = "PAID";
                    if (remaining == 0) break;
                }
            }
            var recordedAt = DateTimeOffset.UtcNow;
            // The first successful-proof save is the automatic confirmation clock.
            // It is not supplied by the browser or reset when evidence is replaced.
            var confirmedAt = withdrawal.BankConfirmedAt ?? withdrawal.ProofUploadedAt ?? recordedAt;
            var postedAt = confirmedAt;
            var month = CarrierMonthlyRules.CurrentMonth(postedAt);
            if (await store.Set<ClosedFinancePeriod>().AnyAsync(p => p.Month == month, ct))
            {
                postedAt = recordedAt;
                store.Set<AuditLog>().Add(new AuditLog { AccountId = accountId, Action = "LATE_WITHDRAWAL_POSTED", EntityType = "AffiliateWithdrawal", EntityId = id,
                    CreatedAt = recordedAt, Details = System.Text.Json.JsonSerializer.Serialize(new { BankConfirmedAt = confirmedAt, PostedAt = postedAt, input.TransactionReference }) });
            }
            // Record an evidenced bank result even when new debt arose after approval.
            // The debt remains recoverable; this confirmation never releases held money.
            withdrawal.Status = "PAID"; withdrawal.TransactionReference = input.TransactionReference;
            withdrawal.BankConfirmedAt = confirmedAt; withdrawal.ProcessedAt = postedAt;
        }
        else if (input.Status == "REJECTED" && withdrawal.Status is "PENDING" or "APPROVED")
        {
            if (withdrawal.ProofUploadedAt != null || withdrawal.ProofImage is { Length: > 0 })
                throw new BusinessException("Đã có chứng từ chuyển tiền thành công; không thể từ chối và trả lại tiền vào ví.", 409);
            if (withdrawal.Status == "APPROVED" && !input.BankPaymentFailedVerified)
                throw new BusinessException("Cần xác minh ngân hàng chưa chuyển tiền hoặc giao dịch đã thất bại, không bị trừ tiền trước khi giải phóng khoản giữ.", 409);
            var reason = input.RejectionReason?.Trim() ?? "";
            if (withdrawal.UserWalletId != null && (reason.Length == 0 || reason.Length > 1000)) throw new BusinessException("Nhập lý do từ chối từ 1 đến 1000 ký tự.");
            withdrawal.RejectionReason = reason;
            if (withdrawal.Status == "APPROVED")
                store.Set<AuditLog>().Add(new AuditLog { AccountId = accountId, Action = "WITHDRAWAL_BANK_FAILURE_VERIFIED", EntityType = "AffiliateWithdrawal", EntityId = id,
                    CreatedAt = DateTimeOffset.UtcNow, Details = System.Text.Json.JsonSerializer.Serialize(new { input.BankPaymentFailedVerified, Reason = reason }) });
            if (withdrawal.UserWalletId is { } userWalletId)
            {
                var wallet = await store.Set<UserWallet>().SingleAsync(w => w.Id == userWalletId, ct);
                UserWalletLedger.Credit(store, wallet, withdrawal.Amount, "WITHDRAWAL_RELEASE", "Withdrawal", id);
            }
            else
            {
                var wallet = await store.Set<AffiliateWallet>().SingleAsync(x => x.Id == withdrawal.WalletId, ct);
                WalletLedger.CreditAvailable(store, wallet, withdrawal.Amount, "Withdrawal", id);
            }
            withdrawal.Status = "REJECTED"; withdrawal.ProcessedAt = DateTimeOffset.UtcNow;
        }
        else throw new BusinessException("Chuyển trạng thái rút tiền không hợp lệ", 409);
        withdrawal.ProcessedByAccountId = accountId;
        await NotifyWithdrawalAsync(withdrawal, ct);
        Audit(accountId, "WITHDRAWAL_" + input.Status, "AffiliateWithdrawal", id); await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task<BankDetailsDto> BankDetailsAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        await RequireAdmin(accountId, ct);
        var withdrawal = await store.Set<AffiliateWithdrawal>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new BusinessException("Không tìm thấy yêu cầu rút tiền", 404);
        RequireWithdrawalOperator(withdrawal, accountId);
        var details = Decrypt(withdrawal.BankDetailsEncrypted);
        Audit(accountId, "VIEW_BANK_DETAILS", "AffiliateWithdrawal", id); await store.SaveChangesAsync(ct); return details;
    }
}
