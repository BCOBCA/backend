using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    public async Task<CarrierBankDto> CarrierBankAsync(Guid actor,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);
        var s=await store.Set<MarketplaceFinanceConfiguration>().AsNoTracking().SingleAsync(ct);
        return new(s.CodBankBin,s.CodBankName,s.CodAccountNumber,s.CodAccountHolder,s.Revision);
    }
    public async Task ConfigureCarrierBankAsync(Guid actor,CarrierBankInput input,CancellationToken ct)
    {
        CarrierCodRules.Bank(input.BankBin,input.BankName,input.AccountNumber,input.AccountHolder);
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var s=await store.Set<MarketplaceFinanceConfiguration>().SingleAsync(ct);
        if(s.Revision!=input.ExpectedRevision)throw new BusinessException("Cấu hình đã thay đổi. Vui lòng tải lại.",409);
        s.CodBankBin=input.BankBin;s.CodBankName=input.BankName.Trim();s.CodAccountNumber=input.AccountNumber;s.CodAccountHolder=input.AccountHolder.Trim();
        s.Revision=Guid.NewGuid();s.UpdatedAt=DateTimeOffset.UtcNow;
        Audit(actor,"COD_BANK_CONFIGURED",s.Id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    private void CodEvent(Guid actor,Guid id,string action,string reason,Guid? evidence=null)
    {
        store.Set<CarrierCodEvent>().Add(new(){TransferId=id,ActorAccountId=actor,Action=action,Reason=reason,EvidenceId=evidence});
        Audit(actor,"COD_"+action,id,"CarrierCodTransfer");
    }
    private async Task<CarrierCodTransfer> CodTransferAsync(Guid id,CancellationToken ct) =>
        await store.Set<CarrierCodTransfer>().SingleOrDefaultAsync(t=>t.Id==id,ct)??throw new BusinessException("Không tìm thấy yêu cầu nhận COD.",404);
    private static void PendingCod(CarrierCodTransfer t,Guid revision)
    {
        if(t.Status!="PENDING" || t.Revision!=revision)throw new BusinessException("Giao dịch đã được xử lý hoặc thay đổi. Vui lòng tải lại.",409);
    }
    public async Task<Guid> CreateCodAsync(Guid actor,CarrierCodCreate input,CancellationToken ct)
        => await CreateCodAsync(actor,input,false,ct);

    private async Task<Guid> CreateCodAsync(Guid actor,CarrierCodCreate input,bool directReceipt,CancellationToken ct)
    {
        Reason(input.Note);MarketplaceMoneyRules.Money(input.Amount);
        var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
        if(input.Id==Guid.Empty || input.From.Year<2000 || input.From>input.To || input.To>today || input.To.DayNumber-input.From.DayNumber>92
            || input.Amount<=0 || decimal.Truncate(input.Amount)!=input.Amount || input.Allocations==null || input.Allocations.Length is <1 or >200
            || input.Allocations.Any(a=>a==null) || input.Allocations.Select(a=>a.ShipmentId).Distinct().Count()!=input.Allocations.Length
            || input.Allocations.Sum(a=>a.CodAmount)!=input.Amount)throw new BusinessException("Kiểm tra kỳ đối soát, số tiền nguyên đồng và phân bổ COD.");
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        await using var tx=store.HasTransaction?null:await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var previous=await store.Set<CarrierCodTransfer>().SingleOrDefaultAsync(t=>t.Id==input.Id,ct);
        if(previous!=null){if(previous.RequestHash!=hash)throw new BusinessException("Mã yêu cầu đã dùng cho nội dung khác.",409);return previous.Id;}
        var bank=directReceipt?new CarrierBankDto("","","","",Guid.Empty):await CarrierBankAsync(actor,ct);
        if(!directReceipt){CarrierCodRules.Bank(bank.BankBin,bank.BankName,bank.AccountNumber,bank.AccountHolder);
            if(bank.Revision!=input.BankRevision)throw new BusinessException("Tài khoản nhận đã thay đổi. Vui lòng tải lại.",409);}
        var orderIds=new HashSet<Guid>();
        foreach(var line in input.Allocations.OrderBy(a=>a.ShipmentId))
        {
            MarketplaceMoneyRules.Money(line.CodAmount);
            var shipment=await store.Set<Shipment>().SingleOrDefaultAsync(s=>s.Id==line.ShipmentId && s.Carrier=="GHN",ct)??throw new BusinessException("Không tìm thấy vận đơn GHN.",404);
            var payment=await store.Set<Payment>().SingleAsync(p=>p.OrderId==shipment.OrderId,ct);
            var at=shipment.DeliveredAt??payment.PaidAt;
            if(at==null || (!directReceipt&&CommerceRules.VietnamDate(at.Value)<input.From) || CommerceRules.VietnamDate(at.Value)>input.To || payment.PaymentMethod!="COD"
                || line.CodAmount<=0 || !orderIds.Add(shipment.OrderId))throw new BusinessException("Vận đơn không thuộc kỳ/không thu COD hoặc trùng đơn. Đơn cũ nhiều kiện cần rà soát riêng.",409);
            // Coordinate both requests and receipt writers; pending reservations never post cash.
            await store.Set<Shipment>().Where(s=>s.Id==shipment.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CreationAttempts,x=>x.CreationAttempts),ct);
            var received=await store.Set<PlatformReceipt>().Where(r=>r.PaymentId==payment.Id).SumAsync(r=>r.Amount,ct);
            var reserved=await (from l in store.Set<CarrierCodLine>() join t in store.Set<CarrierCodTransfer>() on l.TransferId equals t.Id
                join sibling in store.Set<Shipment>() on l.ShipmentId equals sibling.Id where sibling.OrderId==shipment.OrderId && t.Status=="PENDING" select l.Amount).SumAsync(ct);
            var collected=await store.Set<Shipment>().Where(s=>s.OrderId==shipment.OrderId && s.Carrier=="GHN").SumAsync(s=>s.CollectedCodAmount,ct);
            if(line.CodAmount>Math.Min(payment.Amount,collected)-received-reserved)throw new BusinessException("COD đã được nhận hoặc phân bổ cho yêu cầu khác.",409);
        }
        var code="COD"+input.Id.ToString("N")[..20].ToUpperInvariant();
        var transfer=new CarrierCodTransfer{Id=input.Id,RequestHash=hash,Code=code,From=input.From,To=input.To,Amount=input.Amount,
            BankBin=bank.BankBin,BankName=bank.BankName,AccountNumber=bank.AccountNumber,AccountHolder=bank.AccountHolder,
            QrPayload=directReceipt?"":CarrierCodRules.Payload(bank.BankBin,bank.AccountNumber,input.Amount,code),Note=input.Note.Trim(),CreatedBy=actor};
        store.Set<CarrierCodTransfer>().Add(transfer);
        store.Set<CarrierCodLine>().AddRange(input.Allocations.Select(a=>new CarrierCodLine{TransferId=transfer.Id,ShipmentId=a.ShipmentId,Amount=a.CodAmount}));
        CodEvent(actor,transfer.Id,directReceipt?"RECEIPT_RECORDED":"CREATED",input.Note.Trim());await store.SaveChangesAsync(ct);if(tx!=null)await tx.CommitAsync(ct);return transfer.Id;
    }
    public async Task<CarrierCodDetail> CodAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);var t=await CodTransferAsync(id,ct);
        var lines=await (from l in store.Set<CarrierCodLine>().AsNoTracking() join s in store.Set<Shipment>() on l.ShipmentId equals s.Id join o in store.Set<Order>() on s.OrderId equals o.Id
            where l.TransferId==id orderby l.Id select new CarrierBatchLineDto(s.Id,s.TrackingCode,o.OrderCode,l.Amount)).ToArrayAsync(ct);
        var evidence=await store.Set<CarrierCodEvidence>().AsNoTracking().Where(e=>e.TransferId==id).OrderBy(e=>e.CreatedAt)
            .Select(e=>new CarrierCodProof(e.Id,e.FileName,e.ContentType,e.Sha256,e.UploadedBy,e.CreatedAt)).ToArrayAsync(ct);
        var history=await (from e in store.Set<CarrierCodEvent>().AsNoTracking() join a in store.Set<Account>() on e.ActorAccountId equals a.Id
            where e.TransferId==id orderby e.CreatedAt,e.Id select new CarrierCodHistory(e.Id,e.Action,e.Reason,a.Id,a.Email,e.CreatedAt,e.EvidenceId)).ToArrayAsync(ct);
        return new(t.Id,t.Code,t.From,t.To,t.Amount,t.Status,t.Note,new(t.BankBin,t.BankName,t.AccountNumber,t.AccountHolder,Guid.Empty),t.QrPayload,t.BankReference,t.CreatedAt,t.ReceivedAt,t.Revision,lines,evidence,history);
    }
    public async Task AddCodEvidenceAsync(Guid actor,Guid id,CarrierCodEvidenceInput input,CancellationToken ct)
    {
        Reason(input.Reason);CarrierCodRules.Evidence(input.Content,input.ContentType,input.FileName);
        if(input.Id==Guid.Empty)throw new BusinessException("Thiếu mã chứng từ.");
        var hash=Convert.ToHexString(SHA256.HashData(input.Content));
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);var t=await CodTransferAsync(id,ct);
        var old=await store.Set<CarrierCodEvidence>().SingleOrDefaultAsync(e=>e.Id==input.Id,ct);
        if(old!=null){if(old.TransferId!=id || old.Sha256!=hash)throw new BusinessException("Mã chứng từ đã được dùng.",409);return;}
        PendingCod(t,input.ExpectedRevision);
        if(await store.Set<CarrierCodEvidence>().CountAsync(e=>e.TransferId==id,ct)>=10 || await store.Set<CarrierCodEvidence>().AnyAsync(e=>e.TransferId==id&&e.Sha256==hash,ct))
            throw new BusinessException("Ảnh đã đính kèm hoặc đã đủ 10 ảnh chứng từ.",409);
        store.Set<CarrierCodEvidence>().Add(new(){Id=input.Id,TransferId=id,FileName=Path.GetFileName(input.FileName),ContentType=input.ContentType,Content=input.Content,Sha256=hash,UploadedBy=actor});
        t.Revision=Guid.NewGuid();CodEvent(actor,id,"EVIDENCE_ADDED",input.Reason.Trim(),input.Id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task<CarrierCodEvidence> CodEvidenceAsync(Guid actor,Guid id,Guid evidenceId,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var e=await store.Set<CarrierCodEvidence>().AsNoTracking().SingleOrDefaultAsync(e=>e.TransferId==id&&e.Id==evidenceId,ct)??throw new BusinessException("Không tìm thấy chứng từ.",404);
        CodEvent(actor,id,"EVIDENCE_VIEWED","Xem ảnh chứng từ.",evidenceId);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return e;
    }
    public async Task ExportCodQrAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);var t=await CodTransferAsync(id,ct);
        if(t.Status!="PENDING")throw new BusinessException("Chỉ xuất QR cho yêu cầu đang chờ tiền.",409);
        t.Revision=Guid.NewGuid();
        CodEvent(actor,id,"QR_EXPORTED","Xuất QR và thông tin nhận tiền để gửi GHN.");await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task CancelCodAsync(Guid actor,Guid id,CarrierCodCancel input,CancellationToken ct)
    {
        Reason(input.Reason);await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);var t=await CodTransferAsync(id,ct);
        if(t.Status=="CANCELLED")return;PendingCod(t,input.ExpectedRevision);t.Status="CANCELLED";t.Revision=Guid.NewGuid();
        CodEvent(actor,id,"CANCELLED",input.Reason.Trim());await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task ConfirmCodAsync(Guid actor,Guid id,CarrierCodConfirm input,CancellationToken ct)
    {
        Reference(input.BankReference);Reason(input.Reason);Occurred(input.ReceivedAt);MarketplaceMoneyRules.Money(input.Amount);
        var receivedAt=input.ReceivedAt.ToUniversalTime().AddTicks(-(input.ReceivedAt.Ticks%10));
        await using var tx=store.HasTransaction?null:await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);var t=await CodTransferAsync(id,ct);
        if(t.Status=="CONFIRMED")
        {if(!input.BankCreditVerified || t.BankReference!=input.BankReference.Trim() || t.Amount!=input.Amount || t.ReceivedAt!=receivedAt)throw new BusinessException("Xác nhận lặp không khớp giao dịch đã ghi nhận.",409);return;}
        PendingCod(t,input.ExpectedRevision);
        if(!input.BankCreditVerified || input.Amount!=t.Amount || input.ReceivedAt.Year<2000
            || (t.QrPayload!="" && (input.ReceivedAt<t.CreatedAt.AddMinutes(-5) || !await store.Set<CarrierCodEvidence>().AnyAsync(e=>e.TransferId==id,ct))))
            throw new BusinessException("Cần kiểm tra tiền vào ngân hàng và xác nhận đúng số tiền; yêu cầu QR cũ phải có chứng từ.",409);
        var reference=input.BankReference.Trim();
        if(await store.Set<CarrierReconciliation>().AnyAsync(b=>b.BankReference==reference&&b.Status=="CONFIRMED",ct)
            || await store.Set<PlatformReceipt>().AnyAsync(r=>r.Reference==reference,ct))throw new BusinessException("Mã giao dịch ngân hàng đã được ghi nhận.",409);
        await EnsureCarrierCashAvailableAsync(true,input.Amount,input.ReceivedAt,ct,true);
        var lines=await store.Set<CarrierCodLine>().Where(l=>l.TransferId==id).OrderBy(l=>l.ShipmentId).ToArrayAsync(ct);
        var batch=new CarrierReconciliation{Reference=t.Code,BankReference=reference,CodAmount=t.Amount,CashReceived=t.Amount,OccurredAt=receivedAt,ActorAccountId=actor,Note=input.Reason.Trim(),
            DetailsJson=JsonSerializer.Serialize(new CarrierBatchInput(t.Code,reference,input.ReceivedAt,t.Amount,lines.Select(l=>new CarrierAllocation(l.ShipmentId,l.Amount)).ToArray(),[],input.Reason))};
        store.Set<CarrierReconciliation>().Add(batch);
        foreach(var line in lines)
        {
            var shipment=await store.Set<Shipment>().SingleAsync(s=>s.Id==line.ShipmentId,ct);
            await store.Set<Shipment>().Where(s=>s.Id==shipment.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CreationAttempts,x=>x.CreationAttempts),ct);
            var payment=await store.Set<Payment>().SingleAsync(p=>p.OrderId==shipment.OrderId,ct);
            if((shipment.DeliveredAt??payment.PaidAt) is not DateTimeOffset collectedAt || receivedAt<collectedAt)
                throw new BusinessException("Ngày nhận COD không được trước ngày GHN thu tiền vận đơn.",409);
            var received=await store.Set<PlatformReceipt>().Where(r=>r.PaymentId==payment.Id).SumAsync(r=>r.Amount,ct);
            var collected=await store.Set<Shipment>().Where(s=>s.OrderId==shipment.OrderId&&s.Carrier=="GHN").SumAsync(s=>s.CollectedCodAmount,ct);
            if(line.Amount>Math.Min(payment.Amount,collected)-received)throw new BusinessException("COD còn phải thu đã thay đổi. Cần đối chiếu lại.",409);
            store.Set<PlatformReceipt>().Add(new(){PaymentId=payment.Id,ReconciliationId=batch.Id,Source="COD",Reference=batch.Id+":"+payment.Id,Amount=line.Amount,CashAmount=line.Amount,ReceivedAt=batch.OccurredAt,ActorAccountId=actor});
        }
        t.Status="CONFIRMED";t.BankReference=reference;t.ReceivedAt=batch.OccurredAt;t.Revision=Guid.NewGuid();
        CodEvent(actor,id,"CONFIRMED",input.Reason.Trim());await store.SaveChangesAsync(ct);if(tx!=null)await tx.CommitAsync(ct);
    }
}
