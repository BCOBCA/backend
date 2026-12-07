using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceTransferService(ICommerceStore store,IConfiguration config,MarketplaceLedgerService ledger,IRefundSettlementService refunds)
{
    private sealed record Obligation(Guid Owner,Guid? Shop,decimal Amount,string Status,DateTimeOffset CreatedAt,string BankSnapshot="",decimal? CashAmount=null);
    private static string Hash<T>(T value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    private static void Reason(string value)
    {if(string.IsNullOrWhiteSpace(value)||value.Length>2000)throw new BusinessException("Cần nội dung xử lý tối đa 2.000 ký tự.");}
    private static MarketplaceTransferView View(MarketplaceTransfer t)=>new(t.Id,t.SubjectType,t.SubjectId,t.OwnerAccountId,t.BankAccountId,t.BankName,t.MaskedAccountNumber,t.Amount,t.Status,t.BankReference,t.ExecutedAt,t.CreatedAt,t.CheckedAt,t.PreparedByAccountId,t.CheckedByAccountId,t.ProofId,t.Reason,t.Revision,t.ExpectedCashAmount,t.ActualCashAmount,t.RoundingDifference);
    private void Audit(Guid actor,MarketplaceTransfer t,string action,Guid? proof=null,DateTimeOffset? bankResultAt=null)=>store.Set<AuditLog>().Add(new(){AccountId=actor,EntityType="MarketplaceTransfer",EntityId=t.Id,Action=action,CreatedAt=DateTimeOffset.UtcNow,Details=JsonSerializer.Serialize(new{t.SubjectType,t.SubjectId,t.Reason,ProofId=proof,t.BankReference,t.Amount,t.ActualCashAmount,t.RoundingDifference,t.ExecutedAt,BankResultAt=bankResultAt})});

    private async Task<Obligation> SubjectAsync(string type,Guid id,CancellationToken ct)
    {
        if(type=="WITHDRAWAL")
            return await(from w in store.Set<ShopWithdrawal>().AsNoTracking() join shop in store.Set<Store>().IgnoreQueryFilters() on w.StoreId equals shop.Id where w.Id==id select new Obligation(shop.OwnerAccountId,w.StoreId,w.Amount,w.Status,w.CreatedAt,w.DetailsEncrypted)).SingleOrDefaultAsync(ct)
                ??throw new BusinessException("Không tìm thấy yêu cầu rút tiền.",404);
        if(type=="REFUND")
        {
            var data=await(from r in store.Set<Refund>().AsNoTracking() join p in store.Set<Payment>().AsNoTracking() on r.PaymentId equals p.Id join o in store.Set<Order>().AsNoTracking() on p.OrderId equals o.Id join u in store.Set<User>() on o.UserId equals u.Id where r.Id==id select new{Refund=r,Payment=p,Order=o,Owner=u.AccountId}).SingleOrDefaultAsync(ct)
                ??throw new BusinessException("Không tìm thấy khoản phải hoàn.",404);
            if (data.Refund.Destination == "USER_WALLET") throw new BusinessException("Khoản hoàn này được cộng vào ví người dùng, không chuyển ngân hàng riêng.",409);
            if(data.Order.FinanceReviewRequired&&!RefundMoneyRules.ShippingOnly(data.Refund)
                ||data.Payment.Status is not("PAID" or "PARTIALLY_REFUNDED")&&!(RefundMoneyRules.ShippingOnly(data.Refund)&&data.Payment.Status=="REFUNDED")
                ||!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.Id==data.Payment.Id,ct)
                ||data.Refund.Mode=="RETURN_REFUND"&&data.Refund.ReturnReceivedAt==null)
                throw new BusinessException("Khoản hoàn tiền chưa đủ điều kiện thực hiện.",409);
            await ShippingChargeRules.ValidateRefundDeductionAsync(store,data.Refund,ct);
            await RefundMoneyRules.RequireCapacityAsync(store,data.Refund,data.Payment,ct);
            return new(data.Owner,null,RefundMoneyRules.CustomerAmount(data.Refund),data.Refund.Status,data.Refund.CreatedAt,CashAmount:await FinancialCashRules.RefundCashAsync(store,data.Payment.Id,RefundMoneyRules.CustomerAmount(data.Refund),ct));
        }
        throw new BusinessException("Loại khoản chi không hợp lệ.");
    }
    private async Task LockSubjectAsync(string type,Guid id,CancellationToken ct)
    {
        if(type=="REFUND")
        {
            await RefundMoneyRules.LockPaymentAsync(store,id,ct);
            _=await store.Set<Refund>().FromSqlInterpolated($"SELECT *, xmin FROM \"Refunds\" WHERE \"Id\" = {id} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(ct);
        }
        else if(type=="WITHDRAWAL")
        {
            var shop=await store.Set<ShopWithdrawal>().Where(w=>w.Id==id).Select(w=>(Guid?)w.StoreId).SingleOrDefaultAsync(ct);
            if(shop==null)throw new BusinessException("Không tìm thấy yêu cầu rút tiền.",404);
            await MarketplaceLedger.CoordinateAsync(store,shop.Value,ct);
        }
    }
    public async Task<MarketplaceTransferView> StartAsync(Guid actor,StartTransferInput input,CancellationToken ct)
    {
        Reason(input.Reason);MarketplaceMoneyRules.Money(input.ExpectedAmount);
        if(input.Id==Guid.Empty||input.SubjectId==Guid.Empty||input.BankAccountId==Guid.Empty||input.ExpectedAmount<=0||input.SubjectType is not("WITHDRAWAL" or "REFUND"))throw new BusinessException("Thông tin khoản chuyển không hợp lệ.");
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);var hash=Hash(input);
        var old=await store.Set<MarketplaceTransfer>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==input.Id,ct);
        if(old!=null){if(old.RequestHash!=hash)throw new BusinessException("Mã thực hiện đã dùng cho nội dung khác.",409);return View(old);}
        await LockSubjectAsync(input.SubjectType,input.SubjectId,ct);
        if(input.SubjectType=="REFUND")
        {
            var paymentId=await store.Set<Refund>().Where(r=>r.Id==input.SubjectId).Select(r=>r.PaymentId).SingleAsync(ct);
            await RefundMoneyRules.RequireNoOtherExecutionAsync(store,paymentId,input.SubjectId,ct);
            var online=await store.Set<AuditLog>().Where(a=>a.EntityType=="Refund"&&a.EntityId==input.SubjectId&&(a.Action=="ONLINE_REFUND_UNKNOWN"||a.Action=="ONLINE_REFUND_PROCESSING"||a.Action=="ONLINE_REFUND_FAILED"||a.Action=="ONLINE_REFUND_SUCCEEDED")).OrderByDescending(a=>a.CreatedAt).Select(a=>a.Action).FirstOrDefaultAsync(ct);
            if(online is "ONLINE_REFUND_UNKNOWN" or "ONLINE_REFUND_PROCESSING")throw new BusinessException("Cổng thanh toán chưa xác minh kết quả hoàn. Cần đối soát giao dịch gốc trước khi chuyển khoản thủ công.",409);
        }
        var subject=await SubjectAsync(input.SubjectType,input.SubjectId,ct);
        var expectedCash=subject.CashAmount??FinancialCashRules.RoundedCash(subject.Amount);
        if(subject.Status!="APPROVED"||subject.Amount!=input.ExpectedAmount)throw new BusinessException("Khoản chi chưa duyệt hoặc số tiền đã thay đổi.",409);
        if(await store.Set<MarketplaceTransfer>().AnyAsync(t=>t.SubjectType==input.SubjectType&&t.SubjectId==input.SubjectId&&t.Status!="VERIFIED_FAILED",ct))throw new BusinessException("Đang có lần chuyển tiền chưa xác minh hoặc đã chuyển thành công. Cần kiểm tra lần trước.",409);
        MarketplaceBankAccount? bank=null;
        if(expectedCash>0)
        {
            bank=await store.Set<MarketplaceBankAccount>().AsNoTracking().SingleOrDefaultAsync(b=>b.Id==input.BankAccountId,ct);
            if(bank==null||bank.Status!="VERIFIED"||bank.Revision!=input.ExpectedBankRevision||bank.OwnerAccountId!=subject.Owner||bank.StoreId!=subject.Shop
                ||bank.Purpose!=(input.SubjectType=="WITHDRAWAL"?"SHOP_WITHDRAWAL":"CUSTOMER_REFUND"))throw new BusinessException("Cần tài khoản thụ hưởng đã xác minh đúng chủ và đúng khoản chi.",409);
        }
        else if(input.BankAccountId!=null)throw new BusinessException("Khoản chỉ có chênh lệch làm tròn không cần tài khoản chuyển tiền.",409);
        if(!await store.Set<Account>().AnyAsync(a=>a.Id==subject.Owner&&a.Status==1,ct))throw new BusinessException("Chủ tài khoản cần được rà soát trước khi chuẩn bị chuyển tiền.",409);
        if(input.SubjectType=="WITHDRAWAL")
        {
            if(bank!=null&&BankDataProtection.Decrypt(config,subject.BankSnapshot)!=BankDataProtection.Decrypt(config,bank.DetailsEncrypted))throw new BusinessException("Ngân hàng không khớp thông tin shop đã yêu cầu. Không được đổi người nhận.",409);
            if(!await store.Set<ShopLedgerEntry>().AnyAsync(e=>e.StoreId==subject.Shop&&e.Reference=="withdraw-hold:"+input.SubjectId&&e.Amount==-subject.Amount,ct))throw new BusinessException("Chưa khớp khoản giữ tiền của yêu cầu rút.",409);
            var debt=await(from a in store.Set<SellerSettlementAdjustment>() join s in store.Set<SellerSettlement>() on a.SellerSettlementId equals s.Id where s.StoreId==subject.Shop&&a.RemainingAmount>0 select a.RemainingAmount).SumAsync(ct);
            if(await MarketplaceLedger.NetAsync(store,subject.Shop!.Value,ct)-debt<0)throw new BusinessException("Cửa hàng phát sinh công nợ. Cần kiểm tra trước khi chuyển tiền.",409);
        }
        var transfer=new MarketplaceTransfer{Id=input.Id,SubjectType=input.SubjectType,SubjectId=input.SubjectId,OwnerAccountId=subject.Owner,StoreId=subject.Shop,BankAccountId=bank?.Id,BankName=bank?.BankName??"",MaskedAccountNumber=bank?.MaskedAccountNumber??"",BankSnapshotEncrypted=bank?.DetailsEncrypted??"",Amount=subject.Amount,ExpectedCashAmount=expectedCash,PreparedByAccountId=actor,Reason=input.Reason.Trim(),RequestHash=hash};
        store.Set<MarketplaceTransfer>().Add(transfer);Audit(actor,transfer,"PREPARE_BANK_TRANSFER");await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return View(transfer);
    }
    public async Task<MarketplaceTransferView[]> HistoryAsync(Guid actor,string type,Guid id,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);
        var rows=await store.Set<MarketplaceTransfer>().AsNoTracking().Where(t=>t.SubjectType==type&&t.SubjectId==id).OrderByDescending(t=>t.CreatedAt).Take(100).ToArrayAsync(ct);
        return rows.Select(View).ToArray();
    }
    public async Task<TransferContext> ContextAsync(Guid actor,string type,Guid id,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);var subject=await SubjectAsync(type,id,ct);
        return new(subject.Owner,subject.Shop,type=="WITHDRAWAL"?"SHOP_WITHDRAWAL":"CUSTOMER_REFUND",subject.Amount,subject.CashAmount??FinancialCashRules.RoundedCash(subject.Amount),subject.Status);
    }
    public async Task CompleteNonCashRefundAsync(Guid actor,Guid id,NonCashRefundInput input,CancellationToken ct)
    {
        Reason(input.Reason);await ledger.RequireAdminAsync(actor,ct);
        var refund=await store.Set<Refund>().AsNoTracking().SingleOrDefaultAsync(r=>r.Id==id,ct)??throw new BusinessException("Không tìm thấy khoản hoàn.",404);
        if(RefundMoneyRules.CustomerAmount(refund)!=0)throw new BusinessException("Khoản này cần qua lần thực hiện chuyển tiền/làm tròn đã kiểm tra.",409);
        await refunds.SetRefundStatusAsync(actor,id,new("COMPLETED","NO-CASH-REFUND:"+id,input.RestockReturnedItems,input.Reason,DateTimeOffset.UtcNow,0),ct);
    }
    public async Task<FinancialActionHistory[]> EventsAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);
        var events=await store.Set<AuditLog>().AsNoTracking().Where(a=>a.EntityType=="MarketplaceTransfer"&&a.EntityId==id).OrderByDescending(a=>a.CreatedAt).Take(100)
            .Select(a=>new{a.Id,a.AccountId,a.Action,a.Details,a.CreatedAt,Actor=store.Set<Account>().Where(u=>u.Id==a.AccountId).Select(u=>u.Email).FirstOrDefault()??"Hệ thống"}).ToArrayAsync(ct);
        return events.Select(a=>new FinancialActionHistory(a.Id,a.AccountId,a.Actor,a.Action,MarketplaceBankingService.AuditReason(a.Details),a.CreatedAt)).ToArray();
    }
}
