using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    public async Task<Guid> ClaimAsync(Guid actor,CarrierClaimInput input,CancellationToken ct)
    {
        Reference(input.Reference);Reason(input.Reason);MarketplaceMoneyRules.Money(input.Amount);
        if(input.Amount<=0)throw new BusinessException("Số tiền yêu cầu bồi thường phải lớn hơn 0.");
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        if(!await store.Set<Shipment>().AnyAsync(s=>s.Id==input.ShipmentId&&s.Carrier=="GHN",ct))throw new BusinessException("Không tìm thấy vận đơn GHN.",404);
        if(await store.Set<CarrierCompensation>().AnyAsync(c=>c.Reference==input.Reference,ct))throw new BusinessException("Mã hồ sơ bồi thường đã tồn tại.",409);
        var claim=new CarrierCompensation{ShipmentId=input.ShipmentId,Reference=input.Reference,ClaimedAmount=input.Amount,Reason=input.Reason.Trim(),ActorAccountId=actor};
        store.Set<CarrierCompensation>().Add(claim);Audit(actor,"CARRIER_CLAIM_OPEN",claim.Id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return claim.Id;
    }
    public async Task DecideClaimAsync(Guid actor,Guid id,CarrierClaimDecision input,CancellationToken ct)
    {
        Reason(input.Reason);await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var claim=await store.Set<CarrierCompensation>().SingleOrDefaultAsync(c=>c.Id==id,ct)??throw new BusinessException("Không tìm thấy hồ sơ bồi thường.",404);
        if(input.Status==claim.Status){if(input.Status=="PAID"&&(claim.BankReference!=input.BankReference||claim.ApprovedAmount!=input.Amount))throw new BusinessException("Chứng từ nhận tiền không khớp.",409);return;}
        if(claim.Status=="OPEN"&&input.Status is "APPROVED" or "REJECTED")
        {
            MarketplaceMoneyRules.Money(input.Amount);
            if(input.Amount>claim.ClaimedAmount||input.Status=="APPROVED"&&input.Amount<=0)throw new BusinessException("Số tiền được duyệt không hợp lệ.");
            claim.ApprovedAmount=input.Status=="APPROVED"?input.Amount:0;claim.ResolvedAt=DateTimeOffset.UtcNow;
        }
        else if(claim.Status=="APPROVED"&&input.Status=="PAID")
        { Reference(input.BankReference);if(input.Amount!=claim.ApprovedAmount)throw new BusinessException("Tiền thực nhận cần khớp kết quả duyệt.",409);claim.BankReference=input.BankReference;claim.ReceivedAt=DateTimeOffset.UtcNow; }
        else throw new BusinessException("Chuyển trạng thái bồi thường không hợp lệ.",409);
        // Compensation is incoming platform cash. It neither fabricates COD receipts nor
        // credits seller revenue or marks a customer refund paid.
        claim.Status=input.Status;claim.Resolution=input.Reason.Trim();Audit(actor,"CARRIER_CLAIM_"+input.Status,id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
}
