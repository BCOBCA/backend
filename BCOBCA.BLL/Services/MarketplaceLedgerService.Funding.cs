using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    public async Task<FundingReviewDto> FundingAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);
        var order=await store.Set<Order>().AsNoTracking().SingleOrDefaultAsync(o=>o.Id==id,ct)??throw new BusinessException("Không tìm thấy đơn.",404);
        var code=await FundingReviewCodeAsync(order,ct);
        return new(order.FinanceReviewRequired||order.PlatformFeeRateSnapshot==null,await store.Set<OrderItem>().Where(i=>i.OrderId==id).Select(i=>new FundingReviewItem(i.Id,i.ProductName,i.DiscountAmount,i.PlatformVoucherSubsidy)).ToArrayAsync(ct),order.PlatformFeeRateSnapshot,code,code is "MISSING_ORIGINAL_FEE" or "VOUCHER_FUNDING");
    }
    public async Task ReviewFundingAsync(Guid actor,Guid id,FundingReviewInput input,CancellationToken ct)
    {
        Reason(input.Reason);Reference(input.Reference);
        if(input.Items==null||input.Items.Length>100||input.Items.Any(i=>i==null)||input.Items.Select(i=>i.OrderItemId).Distinct().Count()!=input.Items.Length)throw new BusinessException("Phân bổ trợ giá không hợp lệ.");
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var order=await store.Set<Order>().SingleOrDefaultAsync(o=>o.Id==id,ct)??throw new BusinessException("Không tìm thấy đơn.",404);
        if(await FundingReviewCodeAsync(order,ct) is not("MISSING_ORIGINAL_FEE" or "VOUCHER_FUNDING"))throw new BusinessException("Nguyên nhân rà soát không thuộc phân bổ trợ giá hoặc phí gốc. Cần đối chiếu nghiệp vụ tương ứng trước khi gỡ giữ tiền.",409);
        if((!order.FinanceReviewRequired&&order.PlatformFeeRateSnapshot!=null)||order.SettledAt!=null||await store.Set<SellerSettlement>().AnyAsync(s=>store.Set<SellerOrder>().Any(so=>so.Id==s.SellerOrderId&&so.OrderId==id)&&(s.Status=="PAID"||s.SettledAt!=null),ct)
            ||await store.Set<Refund>().AnyAsync(r=>store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&p.OrderId==id)&&r.Status=="COMPLETED",ct))throw new BusinessException("Chỉ rà soát đơn cũ chưa quyết toán, chưa chi trả và chưa thực hiện hoàn tiền.",409);
        var items=await store.Set<OrderItem>().Where(i=>i.OrderId==id).ToArrayAsync(ct);
        var originalRate=order.PlatformFeeRateSnapshot??input.OriginalFeeRate??throw new BusinessException("Dữ liệu cũ chưa có tỷ lệ phí gốc. Cần xác minh tỷ lệ trong chứng từ trước khi rà soát trợ giá.",409);
        PlatformFeeRules.Validate(originalRate);order.PlatformFeeRateSnapshot=originalRate;
        if(input.Items.Length!=items.Length||input.Items.Any(l=>!items.Any(i=>i.Id==l.OrderItemId)))throw new BusinessException("Cần kiểm tra đủ các sản phẩm của đơn.");
        foreach(var item in items){var amount=input.Items.Single(l=>l.OrderItemId==item.Id).Subsidy;MarketplaceMoneyRules.Money(amount);if(amount>item.DiscountAmount)throw new BusinessException("Trợ giá sàn không được vượt giảm giá gốc của sản phẩm.");item.PlatformVoucherSubsidy=amount;}
        var pendingLines=await (from l in store.Set<RefundLine>() join r in store.Set<Refund>() on l.RefundId equals r.Id
                                where items.Select(i=>i.Id).Contains(l.OrderItemId)&&(r.Status=="PENDING"||r.Status=="APPROVED") select l).ToArrayAsync(ct);
        foreach(var line in pendingLines){var item=items.Single(i=>i.Id==line.OrderItemId);line.PlatformVoucherSubsidy=MarketplaceMoneyRules.QuantityRefund(item.PlatformVoucherSubsidy,item.Quantity,0,line.Quantity);}
        foreach(var seller in await store.Set<SellerOrder>().Where(s=>s.OrderId==id).OrderBy(s=>s.StoreId).ToArrayAsync(ct))
        {
            if(seller.StoreId!=null)await MarketplaceLedger.CoordinateAsync(store,seller.StoreId.Value,ct);
            seller.PlatformVoucherSubsidy=items.Where(i=>i.StoreId==seller.StoreId&&i.BrandId==seller.BrandId).Sum(i=>i.PlatformVoucherSubsidy);
            var settlement=await store.Set<SellerSettlement>().SingleOrDefaultAsync(s=>s.SellerOrderId==seller.Id,ct);
            if(settlement==null)continue;
            settlement.GrossAmount=seller.TotalAmount+seller.PlatformVoucherSubsidy;settlement.FeeAmount=decimal.Round(settlement.GrossAmount*originalRate,2,MidpointRounding.AwayFromZero);settlement.NetAmount=settlement.GrossAmount-settlement.FeeAmount;settlement.PlatformVoucherSubsidy=seller.PlatformVoucherSubsidy;
        }
        order.FinanceReviewRequired=false;
        store.Set<AfterSalesEvent>().Add(new AfterSalesEvent{ActorAccountId=actor,OrderId=id,Action="LEGACY_VOUCHER_FUNDING_REVIEW",Reason=input.Reference+": "+input.Reason+"\n"+System.Text.Json.JsonSerializer.Serialize(new{input.Items,OriginalFeeRate=originalRate})});
        Audit(actor,"LEGACY_VOUCHER_FUNDING_REVIEW",id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }

    private async Task<string> FundingReviewCodeAsync(Order order,CancellationToken ct)
    {
        if(order.SettledAt!=null||await store.Set<SellerSettlement>().AnyAsync(s=>store.Set<SellerOrder>().Any(so=>so.Id==s.SellerOrderId&&so.OrderId==order.Id)&&(s.Status=="PAID"||s.SettledAt!=null),ct)
            ||await store.Set<Refund>().AnyAsync(r=>store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&p.OrderId==order.Id)&&r.Status=="COMPLETED",ct))return "CLOSED_FINANCIAL_RECORD";
        if(await store.Set<AuditLog>().AnyAsync(a=>a.EntityType=="Payment"&&a.Action=="ONLINE_DUPLICATE_CAPTURE_REVIEW"&&store.Set<Payment>().Any(p=>p.Id==a.EntityId&&p.OrderId==order.Id),ct))return "DUPLICATE_CAPTURE";
        if(await store.Set<AuditLog>().AnyAsync(a=>a.EntityType=="Order"&&a.EntityId==order.Id&&a.Action=="FINANCE_REVIEW_INCOMPLETE_ACCRUAL",ct))return "INCOMPLETE_ACCRUAL";
        if(order.PlatformFeeRateSnapshot==null)return "MISSING_ORIGINAL_FEE";
        return order.FinanceReviewRequired?"VOUCHER_FUNDING":"NONE";
    }
}
