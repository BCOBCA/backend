using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService(ICommerceStore store,IConfiguration config,BCOBCA.BLL.Interfaces.IFinanceService finance)
{
    public async Task RequireAdminAsync(Guid actor,CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(a => a.Id == actor && a.Status == 1 && (a.Role == "Admin" || a.Role == "SuperAdmin"),ct)) throw new BusinessException("Cần quyền quản trị tài chính.",403);
    }
    public async Task OwnStoreAsync(Guid actor,Guid shop,CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(a => a.Id == actor && a.Status == 1,ct)
            || !await store.Set<Store>().AnyAsync(s => s.Id == shop && s.OwnerAccountId == actor && s.StoreType == 1 && s.DeletedAt == null,ct)) throw new BusinessException("Không tìm thấy cửa hàng của bạn.",404);
    }
    private void Audit(Guid actor,string action,Guid id,string entity = "MarketplaceFinance",object? details=null)
        => store.Set<AuditLog>().Add(new AuditLog { AccountId = actor,Action = action,EntityType = entity,EntityId = id,CreatedAt = DateTimeOffset.UtcNow,Details=details==null?null:JsonSerializer.Serialize(details) });
    private static void Reference(string reference)
    { if (string.IsNullOrWhiteSpace(reference) || reference.Length > 150) throw new BusinessException("Cần mã tham chiếu từ 1–150 ký tự."); }
    private static void Reason(string reason)
    { if (string.IsNullOrWhiteSpace(reason) || reason.Length > 2000) throw new BusinessException("Cần lý do hoặc nội dung xác nhận tối đa 2.000 ký tự."); }
    private static void Occurred(DateTimeOffset at)
    { if (at == default || at > DateTimeOffset.UtcNow.AddMinutes(5)) throw new BusinessException("Thời điểm giao dịch không hợp lệ."); }

    public async Task<FinanceSettingsDto> SettingsAsync(CancellationToken ct)
    {
        var s = await store.Set<MarketplaceFinanceConfiguration>().AsNoTracking().SingleAsync(ct);
        return new(7,s.ShopResponseHours,s.MinimumWithdrawal,s.MaximumWithdrawal,s.Revision,s.SponsorStandardShipping);
    }
    public async Task<FinanceSettingsDto> ConfigureAsync(Guid actor,FinanceSettingsInput input,CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        MarketplaceMoneyRules.Money(input.MinimumWithdrawal);MarketplaceMoneyRules.Money(input.MaximumWithdrawal);
        if (input.ShopResponseHours is < 1 or > 168 || input.MinimumWithdrawal <= 0 || input.MaximumWithdrawal < input.MinimumWithdrawal) throw new BusinessException("Cấu hình tài chính không hợp lệ.");
        var s = await store.Set<MarketplaceFinanceConfiguration>().SingleAsync(ct);
        if (s.Revision != input.ExpectedRevision) throw new BusinessException("Cấu hình vừa thay đổi. Vui lòng tải lại.",409);
        s.ShopResponseHours = input.ShopResponseHours;s.MinimumWithdrawal = input.MinimumWithdrawal;s.MaximumWithdrawal = input.MaximumWithdrawal;s.SponsorStandardShipping = input.SponsorStandardShipping;s.Revision = Guid.NewGuid();s.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(actor,"FINANCE_CONFIGURATION",s.Id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await SettingsAsync(ct);
    }
    public async Task<Guid> RecordReceiptAsync(Guid actor,ReceiptInput input,CancellationToken ct)
    {
        Reference(input.Reference);Reason(input.Reason);Occurred(input.ReceivedAt);MarketplaceMoneyRules.Money(input.Amount);
        var receivedAt=input.ReceivedAt.ToUniversalTime();
        input=input with{ReceivedAt=receivedAt.AddTicks(-(receivedAt.Ticks%10))};
        await using var tx = await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var existing = await store.Set<PlatformReceipt>().SingleOrDefaultAsync(r => r.Reference == input.Reference,ct);
        if (existing != null)
        { if (existing.PaymentId != input.PaymentId || existing.Amount != input.Amount || existing.ReceivedAt != input.ReceivedAt) throw new BusinessException("Mã biên nhận đã dùng cho giao dịch khác.",409);return existing.Id; }
        if(input.Evidence==null||!input.BankResultVerified||decimal.Truncate(input.Amount)!=input.Amount)throw new BusinessException("Cần số tiền nguyên đồng thực nhận, ảnh chứng từ và xác nhận đã kiểm tra ngân hàng.",409);
        var payment = await store.Set<Payment>().SingleOrDefaultAsync(p => p.Id == input.PaymentId,ct) ?? throw new BusinessException("Không tìm thấy thanh toán.",404);
        if (payment.PaymentMethod == "COD") throw new BusinessException("Tiền COD phải được phân bổ qua phiên đối soát vận chuyển.",409);
        var received = await store.Set<PlatformReceipt>().Where(r => r.PaymentId == payment.Id).SumAsync(r => r.Amount,ct);
        if (input.Amount <= 0 || input.Amount > payment.Amount-received) throw new BusinessException("Biên nhận vượt số tiền còn thiếu.",409);
        var receipt = new PlatformReceipt { PaymentId = payment.Id,Source = "ONLINE",Reference = input.Reference,Amount = input.Amount,CashAmount = input.Amount,ReceivedAt = input.ReceivedAt.ToUniversalTime(),ActorAccountId = actor };
        store.Set<PlatformReceipt>().Add(receipt);
        MarketplaceBankingService.AddProof(store,actor,actor,"RECEIPT",receipt.Id,input.Evidence);
        // Explicit admin evidence workflow; a browser redirect alone never marks payment successful.
        if (received+input.Amount == payment.Amount && payment.Status is not("PAID" or "PARTIALLY_REFUNDED" or "REFUNDED"))
        {
            payment.Status = "PAID";payment.PaidAt ??= input.ReceivedAt;
            var order = await store.Set<Order>().SingleAsync(o => o.Id == payment.OrderId,ct);order.PaymentStatus = "PAID";
            store.Set<PaymentTransaction>().Add(new(){PaymentId=payment.Id,Provider="BANK_RECONCILIATION",TransactionCode=input.Reference,EventId="bank-receipt:"+payment.Id,Amount=payment.Amount,Status="SUCCESS",CreatedAt=input.ReceivedAt.ToUniversalTime(),ResponseData="{}"});
            if(order.Status=="CANCELLED"&&!await store.Set<Refund>().AnyAsync(r=>r.PaymentId==payment.Id&&r.Status!="REJECTED",ct))
                store.Set<Refund>().Add(new(){PaymentId=payment.Id,Amount=payment.Amount,Mode="CANCELLATION",Status="APPROVED",ReturnStage="APPROVED_REFUND",Reason="Tiền vào ngân hàng sau khi đơn đã hủy; hoàn lại khách theo chứng từ thực nhận.",IdempotencyKey="late-receipt:"+payment.Id,RequestHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("late-receipt:"+payment.Id))),CreatedAt=DateTimeOffset.UtcNow});
        }
        Audit(actor,"RECORD_PLATFORM_RECEIPT",receipt.Id,details:new{input.Reason,input.Amount,input.ReceivedAt,input.Reference});await store.SaveChangesAsync(ct);
        if (received+input.Amount == payment.Amount && await store.Set<Order>().AnyAsync(o => o.Id == payment.OrderId && (o.Status == "DELIVERED" || o.Status == "COMPLETED"),ct)
            && !await store.Set<SellerSettlement>().AnyAsync(s=>store.Set<SellerOrder>().Any(so=>so.Id==s.SellerOrderId&&so.OrderId==payment.OrderId),ct))
            await finance.AccrueOrderAsync(payment.OrderId,ct);
        await tx.CommitAsync(ct);return receipt.Id;
    }
    public async Task<Guid> RecordChargeAsync(Guid actor,ShippingChargeInput input,CancellationToken ct)
    {
        Reference(input.Reference);Reason(input.Reason);MarketplaceMoneyRules.Money(input.EstimatedAmount);if (input.ActualAmount is decimal actual) MarketplaceMoneyRules.Money(actual);
        if (input.Kind is not ("OUTBOUND" or "RETURN_TO_SENDER" or "CUSTOMER_RETURN" or "REDELIVERY" or "COD" or "TRANSFER" or "SURCHARGE")
            || input.Payer is not ("PLATFORM" or "SHOP" or "CUSTOMER" or "CARRIER" or "UNASSIGNED")) throw new BusinessException("Loại phí hoặc bên chịu phí không hợp lệ.");
        await using var tx = await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var existing = await store.Set<ShippingCharge>().SingleOrDefaultAsync(c => c.Reference == input.Reference,ct);
        if (existing != null)
        {
            if (existing.ShipmentId != input.ShipmentId || existing.Kind != input.Kind || existing.EstimatedAmount != input.EstimatedAmount) throw new BusinessException("Mã phí đã được sử dụng.",409);
            if (existing.ActualAmount != null)
            { if (existing.ActualAmount != input.ActualAmount || existing.Payer != input.Payer) throw new BusinessException("Phí đã xác nhận, cần tạo điều chỉnh có lịch sử.",409);return existing.Id; }
            if (input.ActualAmount == null) return existing.Id;
            existing.ActualAmount = input.ActualAmount;existing.ActualConfirmedAt = DateTimeOffset.UtcNow;existing.Payer = input.Payer;existing.Reason = input.Reason.Trim();existing.ActorAccountId = actor;
            if (input.Payer == "SHOP" && input.ActualAmount > 0 && existing.StoreId != null)
            {
                await MarketplaceLedger.CoordinateAsync(store,existing.StoreId.Value,ct);
                MarketplaceLedger.Post(store,existing.StoreId.Value,"SHIPPING_DEBIT",-input.ActualAmount.Value,"charge:"+existing.Id,input.Reason,actor: actor,sourceId: existing.Id);
            }
            Audit(actor,"CONFIRM_SHIPPING_CHARGE",existing.Id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return existing.Id;
        }
        var shipment = await store.Set<Shipment>().SingleOrDefaultAsync(s => s.Id == input.ShipmentId,ct) ?? throw new BusinessException("Không tìm thấy vận đơn.",404);
        var shops = await store.Set<OrderItem>().Where(i => i.OrderId == shipment.OrderId).Select(i => i.StoreId).Distinct().ToArrayAsync(ct);
        if (shops.Length != 1 || shops[0] == null) throw new BusinessException("Cần xác minh cửa hàng của vận đơn.",409);
        var charge = new ShippingCharge { ShipmentId = shipment.Id,StoreId = shops[0],Kind = input.Kind,Payer = input.Payer,Reference = input.Reference,EstimatedAmount = input.EstimatedAmount,ActualAmount = input.ActualAmount,ActualConfirmedAt = input.ActualAmount != null ? DateTimeOffset.UtcNow : null,Reason = input.Reason.Trim(),ActorAccountId = actor };
        store.Set<ShippingCharge>().Add(charge);
        if (input.Payer == "SHOP" && input.ActualAmount > 0)
        {
            await MarketplaceLedger.CoordinateAsync(store,shops[0]!.Value,ct);
            MarketplaceLedger.Post(store,shops[0]!.Value,"SHIPPING_DEBIT",-input.ActualAmount.Value,"charge:"+charge.Id,input.Reason,shipment.OrderId,actor: actor);
        }
        Audit(actor,"RECORD_SHIPPING_CHARGE",charge.Id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return charge.Id;
    }
    public async Task<Guid> ReconcileAsync(Guid actor,CarrierBatchInput input,CancellationToken ct)
    {
        Reference(input.Reference);Reason(input.Note);Occurred(input.OccurredAt);MarketplaceMoneyRules.Money(input.CashReceived);
        if (input.Allocations == null || input.ChargeIds == null || input.Allocations.Length > 200 || input.ChargeIds.Length > 500
            || input.Allocations.Any(a => a == null) || input.Allocations.Select(a => a.ShipmentId).Distinct().Count() != input.Allocations.Length || input.ChargeIds.Distinct().Count() != input.ChargeIds.Length) throw new BusinessException("Danh sách đối soát không hợp lệ.");
        if(input.ChargeIds.Length != 0)throw new BusinessException("COD phải chuyển đủ; phí GHN được đối soát và thanh toán riêng, không cấn trừ.",409);
        await using var tx = await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        if (await store.Set<CarrierReconciliation>().AnyAsync(b => b.Reference == input.Reference,ct)) throw new BusinessException("Mã phiên đã tồn tại. Mở phiên cũ để kiểm tra, không ghi nhận lại.",409);
        var charges = await store.Set<ShippingCharge>().Where(c => input.ChargeIds.Contains(c.Id)).OrderBy(c => c.Id).ToArrayAsync(ct);
        if (charges.Length != input.ChargeIds.Length || charges.Any(c => c.ActualAmount == null || c.Payer == "CARRIER")) throw new BusinessException("Phí cần được xác nhận thực tế và thuộc trách nhiệm thanh toán của sàn trước khi đối soát.",409);
        var fees = charges.Sum(c => c.ActualAmount!.Value-c.OffsetAmount-c.CashPaidAmount);
        var allocations = new List<(Payment Payment,decimal Amount)>();
        foreach (var line in input.Allocations)
        {
            MarketplaceMoneyRules.Money(line.CodAmount);
            var shipment = await store.Set<Shipment>().SingleOrDefaultAsync(s => s.Id == line.ShipmentId && s.Carrier == "GHN",ct) ?? throw new BusinessException("Không tìm thấy vận đơn GHN.",404);
            var payment = await store.Set<Payment>().SingleAsync(p => p.OrderId == shipment.OrderId,ct);
            var previous = await store.Set<PlatformReceipt>().Where(r => r.PaymentId == payment.Id).SumAsync(r => r.Amount,ct);
            if (payment.PaymentMethod != "COD" || payment.PaidAt == null || line.CodAmount <= 0 || line.CodAmount > payment.Amount-previous
                || allocations.Any(a => a.Payment.Id == payment.Id)) throw new BusinessException("Phân bổ COD không khớp tiền đã thu hoặc đã đối soát.",409);
            allocations.Add((payment,line.CodAmount));
        }
        var amounts = MarketplaceMoneyRules.CarrierCash(allocations.Sum(a => a.Amount),fees,input.CashReceived);
        if (input.CashReceived > 0) Reference(input.BankReference);
        var batch = new CarrierReconciliation { Reference = input.Reference,BankReference = input.BankReference?.Trim() ?? "",CodAmount = allocations.Sum(a => a.Amount),FeeOffset = amounts.Offset,CashReceived = input.CashReceived,Difference = amounts.Difference,Status = amounts.Difference == 0 ? "CONFIRMED" : "EXCEPTION",OccurredAt = input.OccurredAt.ToUniversalTime(),ActorAccountId = actor,Note = input.Note.Trim(),DetailsJson = JsonSerializer.Serialize(input) };
        store.Set<CarrierReconciliation>().Add(batch);
        if (batch.Status == "CONFIRMED")
        {
            var offset = amounts.Offset;
            foreach (var charge in charges)
            {
                var used = Math.Min(offset,charge.ActualAmount!.Value-charge.OffsetAmount-charge.CashPaidAmount);
                charge.OffsetAmount += used;offset -= used;
                if (used > 0) store.Set<CarrierChargeAllocation>().Add(new CarrierChargeAllocation { ReconciliationId = batch.Id,ShippingChargeId = charge.Id,Amount = used,OccurredAt = batch.OccurredAt });
            }
            var remainingOffset = amounts.Offset;
            foreach (var allocation in allocations)
            {
                var used = Math.Min(remainingOffset,allocation.Amount);remainingOffset -= used;
                store.Set<PlatformReceipt>().Add(new PlatformReceipt { PaymentId = allocation.Payment.Id,ReconciliationId = batch.Id,Source = "COD",Reference = batch.Id+":"+allocation.Payment.Id,Amount = allocation.Amount,OffsetAmount = used,CashAmount = allocation.Amount-used,ReceivedAt = batch.OccurredAt,ActorAccountId = actor });
            }
        }
        Audit(actor,"CARRIER_RECONCILIATION_"+batch.Status,batch.Id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return batch.Id;
    }
    public async Task<CarrierBatchDetailDto> CarrierBatchAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);
        var batch = await store.Set<CarrierReconciliation>().AsNoTracking().SingleOrDefaultAsync(b => b.Id == id,ct) ?? throw new BusinessException("Không tìm thấy phiên đối soát.",404);
        var input = JsonSerializer.Deserialize<CarrierBatchInput>(batch.DetailsJson) ?? throw new BusinessException("Thiếu chi tiết chứng từ đối soát.",409);
        var ids = input.Allocations.Select(a => a.ShipmentId).ToArray();
        var shipments = await (from s in store.Set<Shipment>() join o in store.Set<Order>() on s.OrderId equals o.Id where ids.Contains(s.Id) select new { s.Id,s.TrackingCode,o.OrderCode }).ToArrayAsync(ct);
        return new(input,batch.Status,batch.CodAmount,batch.FeeOffset,batch.Difference,input.Allocations.Select(a => new CarrierBatchLineDto(a.ShipmentId,shipments.Single(s => s.Id == a.ShipmentId).TrackingCode ?? "",shipments.Single(s => s.Id == a.ShipmentId).OrderCode,a.CodAmount)).ToArray());
    }
    public async Task PayChargeAsync(Guid actor,Guid id,ChargePaymentInput input,CancellationToken ct)
    {
        Reference(input.Reference);Reason(input.Reason);MarketplaceMoneyRules.Money(input.Amount);
        await using var tx = await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        if (await store.Set<ShopLedgerEntry>().AnyAsync(e => e.Reference == "carrier-cash:"+input.Reference,ct)) throw new BusinessException("Mã chi phí đã được ghi nhận.",409);
        var charge = await store.Set<ShippingCharge>().SingleOrDefaultAsync(c => c.Id == id,ct) ?? throw new BusinessException("Không tìm thấy khoản phí.",404);
        if (charge.Payer == "CARRIER" || charge.ActualAmount == null || input.Amount <= 0 || input.Amount > charge.ActualAmount-charge.OffsetAmount-charge.CashPaidAmount || charge.StoreId == null) throw new BusinessException("Khoản phí không thuộc trách nhiệm sàn hoặc số tiền vượt phí còn phải trả.",409);
        await MarketplaceLedger.CoordinateAsync(store,charge.StoreId.Value,ct);charge.CashPaidAmount += input.Amount;
        MarketplaceLedger.Post(store,charge.StoreId.Value,"CARRIER_CASH",0,"carrier-cash:"+input.Reference,input.Reason,cash: -input.Amount,actor: actor,sourceId: id);
        Audit(actor,"PAY_CARRIER_CHARGE",id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
}
