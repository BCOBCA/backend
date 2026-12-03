using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    public async Task<FinanceSettlementDetail> SettlementDetailAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);
        var row=NormalizeSettlementPreview(await SettlementRecords().SingleOrDefaultAsync(r=>r.Id==id,ct)??throw new BusinessException("Không tìm thấy khoản quyết toán.",404));
        var order=await store.Set<Order>().AsNoTracking().SingleAsync(o=>o.Id==row.OrderId,ct);
        var payment=await store.Set<Payment>().AsNoTracking().SingleAsync(p=>p.OrderId==order.Id,ct);
        var settlement=await store.Set<SellerSettlement>().AsNoTracking().SingleOrDefaultAsync(s=>s.Id==id,ct);
        var charges=await store.Set<ShippingCharge>().Where(c=>c.StoreId==row.StoreId&&c.Payer=="SHOP"&&store.Set<Shipment>().Any(s=>s.Id==c.ShipmentId&&s.OrderId==order.Id)).SumAsync(c=>c.ActualAmount??0,ct);
        var history=await store.Set<AfterSalesEvent>().AsNoTracking().Where(e=>e.OrderId==order.Id).OrderByDescending(e=>e.CreatedAt).Take(100)
            .Select(e=>new CaseEventDto(e.Id,e.Action,e.Reason,e.CreatedAt,e.ActorAccountId,store.Set<Account>().Where(a=>a.Id==e.ActorAccountId).Select(a=>a.Email).FirstOrDefault()??"Hệ thống")).ToArrayAsync(ct);
        return new(row,payment.PaymentMethod,payment.Status,settlement?.GrossAmount??row.SecondaryAmount,settlement?.RefundedGross??0,charges,row.Amount-charges,order.DeliveredAt,order.ProtectionExpiresAt,settlement?.SettledAt,history);
    }

    public async Task<PageResult<CaseEventDto>> ShopHistoryAsync(Guid actor,Guid id,FinancePeriod q,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);var(from,end,_)=Range(q);
        if(!await store.Set<Store>().IgnoreQueryFilters().AnyAsync(s=>s.Id==id,ct))throw new BusinessException("Không tìm thấy cửa hàng.",404);
        var source=store.Set<ShopLedgerEntry>().AsNoTracking().Where(e=>e.StoreId==id&&e.CreatedAt>=from&&e.CreatedAt<end);
        var total=await source.CountAsync(ct);
        var rows=await source.OrderByDescending(e=>e.CreatedAt).ThenBy(e=>e.Id).Skip((q.Page-1)*q.PageSize).Take(q.PageSize)
            .Select(e=>new CaseEventDto(e.Id,e.Type,e.Reason+"\nTham chiếu: "+e.Reference,e.CreatedAt,e.ActorAccountId,store.Set<Account>().Where(a=>a.Id==e.ActorAccountId).Select(a=>a.Email).FirstOrDefault()??"Hệ thống")).ToArrayAsync(ct);
        return new(rows,q.Page,q.PageSize,total);
    }

    public async Task<FinanceExecutionSummary> ExecutionSummaryAsync(Guid actor,string type,FinancePeriod q,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);var(from,end,_)=Range(q);
        if(type is not("WITHDRAWAL" or "REFUND"))throw new BusinessException("Loại khoản chi không hợp lệ.");
        var obligations=type=="WITHDRAWAL"
            ?store.Set<ShopWithdrawal>().Where(w=>q.StoreId==null||w.StoreId==q.StoreId).Select(w=>new{w.Id,w.Status,w.Amount,w.CreatedAt,w.CompletedAt,Cash=w.ActualCashAmount??w.Amount})
            :store.Set<Refund>().Where(r=>q.StoreId==null||store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&store.Set<OrderItem>().Any(i=>i.OrderId==p.OrderId&&i.StoreId==q.StoreId))).Select(r=>new{r.Id,r.Status,Amount=r.Amount-r.ShippingDeductionAmount,r.CreatedAt,r.CompletedAt,Cash=r.ActualCashAmount??(r.Amount-r.ShippingDeductionAmount)});
        if(q.PaymentMethod is not(null or "" or "ALL")){
            if(type=="WITHDRAWAL"&&q.PaymentMethod!="BANK_TRANSFER")obligations=obligations.Where(r=>false);
            else if(type=="REFUND")obligations=obligations.Where(r=>store.Set<Refund>().Any(f=>f.Id==r.Id&&store.Set<Payment>().Any(p=>p.Id==f.PaymentId&&p.PaymentMethod==q.PaymentMethod)));
        }
        var source=obligations.Where(r=>r.CreatedAt>=from&&r.CreatedAt<end);
        var pending=await source.Where(r=>r.Status=="PENDING").SumAsync(r=>r.Amount,ct);
        var approved=await source.Where(r=>r.Status=="APPROVED").SumAsync(r=>r.Amount,ct);
        // Cash belongs to its actual execution period, even when the request was made earlier.
        var paid=await obligations.Where(r=>(r.Status=="PAID"||r.Status=="COMPLETED")&&r.CompletedAt>=from&&r.CompletedAt<end&&r.Cash>0).SumAsync(r=>r.Cash,ct);
        var processing=await source.Where(r=>store.Set<MarketplaceTransfer>().Any(t=>t.SubjectType==type&&t.SubjectId==r.Id&&(t.Status=="PROCESSING"||t.Status=="UNKNOWN"))).SumAsync(r=>r.Amount,ct);
        var failed=source.Where(r=>r.Status=="FAILED"||r.Status!="COMPLETED"&&r.Status!="PAID"&&store.Set<MarketplaceTransfer>().Where(t=>t.SubjectType==type&&t.SubjectId==r.Id).OrderByDescending(t=>t.CreatedAt).Select(t=>t.Status).FirstOrDefault()=="VERIFIED_FAILED");
        var failedAmount=await failed.SumAsync(r=>r.Amount,ct);var failedCount=await failed.CountAsync(ct);await tx.CommitAsync(ct);
        return new(pending,approved,paid,processing,failedAmount,failedCount);
    }
}
