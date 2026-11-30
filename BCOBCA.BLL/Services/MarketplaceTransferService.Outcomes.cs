using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceTransferService
{
    public async Task<MarketplaceTransferView> RecordOutcomeAsync(Guid actor,Guid id,TransferOutcomeInput input,CancellationToken ct)
    {
        Reason(input.Reason);MarketplaceMoneyRules.Money(input.Amount);
        if(input.Status is not("UNKNOWN" or "SUCCEEDED" or "VERIFIED_FAILED")||input.BankReference==null||input.BankReference.Length>150)throw new BusinessException("Kết quả chuyển tiền không hợp lệ.");
        var actual=input.ExecutedAt?.ToUniversalTime();if(actual!=null)actual=actual.Value.AddTicks(-(actual.Value.Ticks%10));
        input=input with{ExecutedAt=actual,BankReference=input.BankReference.Trim()};var hash=Hash(input);
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        var transfer=await store.Set<MarketplaceTransfer>().FromSqlInterpolated($"SELECT *, xmin FROM \"MarketplaceTransfers\" WHERE \"Id\" = {id} FOR UPDATE").SingleOrDefaultAsync(ct)??throw new BusinessException("Không tìm thấy lần chuyển tiền.",404);
        if(transfer.Status==input.Status&&transfer.OutcomeHash==hash)return View(transfer);
        if(transfer.Revision!=input.ExpectedRevision||transfer.Status is not("PROCESSING" or "UNKNOWN"))throw new BusinessException("Lần chuyển tiền đã có kết quả hoặc vừa thay đổi. Cần tải lại.",409);
        if(input.Amount!=transfer.Amount)throw new BusinessException("Số tiền không khớp nghĩa vụ đã duyệt. Giữ nguyên khoản đang xử lý để đối chiếu.",409);
        var expectedCash=transfer.ExpectedCashAmount;
        decimal? cash=null;
        if(input.Status=="SUCCEEDED")
        {
            cash=input.CashAmount??(expectedCash==transfer.Amount?transfer.Amount:throw new BusinessException("Cần nhập số tiền thực tế đã chuyển sau làm tròn.",409));
            if(cash!=expectedCash)throw new BusinessException("Tiền thực chuyển không khớp mức làm tròn đã tính, có tính chênh lệch các lần hoàn trước.",409);
            if(cash==0)
            {
                if(input.BankReference!="")throw new BusinessException("Khoản không phát sinh tiền chuyển không được nhập mã giao dịch ngân hàng.",409);
                actual??=DateTimeOffset.UtcNow;actual=actual.Value.AddTicks(-(actual.Value.Ticks%10));
            }
        }
        await LockSubjectAsync(transfer.SubjectType,transfer.SubjectId,ct);
        var subject=await SubjectAsync(transfer.SubjectType,transfer.SubjectId,ct);
        if(subject.Status!="APPROVED"||subject.Amount!=transfer.Amount||(subject.CashAmount??FinancialCashRules.RoundedCash(subject.Amount))!=expectedCash)throw new BusinessException("Nghĩa vụ tài chính vừa thay đổi. Cần đối chiếu trước khi xác nhận.",409);
        if(input.Status!="UNKNOWN")
        {
            if(!input.BankResultVerified||actual==null||actual.Value.Year<2000||actual.Value<subject.CreatedAt||actual.Value>DateTimeOffset.UtcNow.AddMinutes(5)
                ||cash!=0&&input.Evidence==null||input.Status=="SUCCEEDED"&&cash!=0&&string.IsNullOrWhiteSpace(input.BankReference))throw new BusinessException("Cần ngày thực tế, ảnh chứng từ và xác nhận đã kiểm tra kết quả; khoản chỉ làm tròn không tạo chuyển tiền ngân hàng.",409);
        }
        else if(actual!=null||input.BankResultVerified)throw new BusinessException("Chưa rõ kết quả thì chưa được xác nhận ngày đã chuyển hoặc kết quả ngân hàng.",409);
        if(input.Status=="SUCCEEDED")
        {
            if(await store.Set<MarketplaceTransfer>().AnyAsync(t=>t.Id!=id&&t.Status=="SUCCEEDED"&&t.BankReference==input.BankReference,ct)
                ||await store.Set<ShopWithdrawal>().AnyAsync(w=>w.Status=="PAID"&&w.TransferReference==input.BankReference,ct)
                ||await store.Set<Refund>().AnyAsync(r=>r.Status=="COMPLETED"&&r.ProviderRefundCode==input.BankReference,ct))throw new BusinessException("Mã chuyển tiền đã được ghi nhận. Cần kiểm tra giao dịch cũ.",409);
        }
        if(input.Evidence!=null)transfer.ProofId=MarketplaceBankingService.AddProof(store,actor,transfer.OwnerAccountId,"TRANSFER",id,input.Evidence).Id;
        transfer.Status=input.Status;transfer.BankReference=cash==0?"ROUNDING:"+id:input.BankReference;transfer.ExecutedAt=input.Status=="SUCCEEDED"?actual:null;transfer.ActualCashAmount=cash;transfer.RoundingDifference=cash!=null?transfer.Amount-cash:null;transfer.CheckedAt=DateTimeOffset.UtcNow;transfer.CheckedByAccountId=actor;transfer.Reason=input.Reason.Trim();transfer.OutcomeHash=hash;transfer.Revision=Guid.NewGuid();
        if(input.Status=="SUCCEEDED")
        {
            if(transfer.SubjectType=="WITHDRAWAL")await ledger.DecideWithdrawalAsync(actor,transfer.SubjectId,new("PAID",input.Reason,transfer.BankReference,actual,cash),ct,actualBankPaymentVerified:true);
            else await refunds.SetRefundStatusAsync(actor,transfer.SubjectId,new("COMPLETED",transfer.BankReference,input.RestockReturnedItems,input.Reason,actual,cash),ct);
        }
        else if(input.Status=="VERIFIED_FAILED"&&transfer.SubjectType=="WITHDRAWAL")
            await ledger.DecideWithdrawalAsync(actor,transfer.SubjectId,new("FAILED",input.Reason),ct);
        Audit(actor,transfer,"BANK_TRANSFER_"+input.Status,transfer.ProofId,actual);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return View(transfer);
    }
}
