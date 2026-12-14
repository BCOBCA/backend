using System.Text;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    private IQueryable<FinanceRecordDto> RecordsSource(string section,DateTimeOffset at,bool settledFeesOnly = false)
    {
        var names = store.Set<Store>().IgnoreQueryFilters();
        switch (section)
        {
            case "CARRIER_DEBTS":return CarrierDebts(at);
            case "COD_DEBTS":return CarrierDebts(at).Where(r=>r.Type=="COD_RECEIVABLE"||r.Type=="COD_PERIOD_RECEIPT");
            case "CARRIER_FEE_CREDITS":return CarrierDebts(at).Where(r=>r.Type=="CARRIER_FEE_CREDIT"||r.Type=="CARRIER_FEE_CONTROL_CREDIT");
            case "CASH":return CashRecords();
            case "EVENTS":return AllEvents();
            case "PAYMENT_EVENTS":return PaymentEvents();
            case "ONLINE_PAYMENTS":return PaymentEvents().Where(r=>r.Type=="ONLINE_CAPTURE"||r.Type=="WALLET_PAYMENT");
            case "COMPLETED_REFUNDS":
                return from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id
                       join o in store.Set<Order>() on p.OrderId equals o.Id where r.Status=="COMPLETED"&&r.CompletedAt!=null
                       select new FinanceRecordDto {Id=r.Id,Type="REFUND_COMPLETED",Category="REFUND",Code=o.OrderCode,OrderId=o.Id,
                           StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>i.StoreId).FirstOrDefault(),StoreName="Hoàn khách",
                           Amount=r.Amount-r.ShippingDeductionAmount,Status="COMPLETED",Reference=r.ProviderRefundCode,Reason=r.Reason,
                           PaymentMethod=p.PaymentMethod,CreatedAt=r.CompletedAt!.Value};
            case "COD_PAYMENTS":return PaymentEvents().Where(r=>r.Type=="COD_COLLECTION");
            case "INTERNAL":return InternalEvents();
            case "ADJUSTMENTS":return InternalEvents().Where(r=>r.Category=="ADJUSTMENT");
            case "ECONOMICS":return EconomicEvents(settledFeesOnly);
            case "REVENUE":return EconomicEvents(settledFeesOnly).Where(r=>r.Category=="REVENUE");
            case "COSTS":return EconomicEvents(settledFeesOnly).Where(r=>r.Category=="COST");
            case "VOUCHER_COST":return EconomicEvents(settledFeesOnly).Where(r=>r.Type=="PLATFORM_VOUCHER_COST"||r.Type=="VOUCHER_COST_REVERSAL");
            case "SHOP_PAYMENTS":return CashRecords().Where(r=>r.Type=="WITHDRAW_PAID"||r.Type=="LEGACY_SHOP_PAID");
            case "SHOP_HISTORY":
                return from e in store.Set<ShopLedgerEntry>()
                       select new FinanceRecordDto {Id=e.Id,Type=e.Type,Code=e.Reference,OrderId=e.OrderId,StoreId=e.StoreId,
                           StoreName=names.Where(s=>s.Id==e.StoreId).Select(s=>s.Name).FirstOrDefault()??"Cửa hàng cũ",Amount=e.Amount,
                           SecondaryAmount=e.CashAmount,FeeAmount=e.OffsetAmount,Status="POSTED",Reference=e.Reference,Reason=e.Reason,
                           CreatedAt=e.CreatedAt,Category="INTERNAL"};
            case "FEE_PAYMENTS":
                return store.Set<CarrierFeePayment>().Select(p=>new FinanceRecordDto{Id=p.Id,Type="CARRIER_FEE_PAYMENT",Code=p.BankReference,StoreName="GHN",Amount=p.Amount,Status="PAID",Reference=p.BankReference,Reason=p.Reason,CreatedAt=p.PaidAt});
            case "COD_TRANSFERS":
                return store.Set<CarrierCodTransfer>().Select(t=>new FinanceRecordDto{Id=t.Id,Type=t.QrPayload==""?"COD_RECEIPT":"COD_TRANSFER",Code=t.Code,StoreName="GHN",Amount=t.Amount,FeeAmount=0,SecondaryAmount=0,Status=t.Status,Reference=t.BankReference,Reason=t.Note,CreatedAt=t.ReceivedAt??t.CreatedAt});
            case "COD_SHIPMENTS":
                return from s in store.Set<Shipment>() join p in store.Set<Payment>() on s.OrderId equals p.OrderId
                    where s.Carrier=="GHN" && p.PaymentMethod=="COD" && s.CollectedCodAmount>0
                    let matched=store.Set<PlatformReceipt>().Where(r=>r.PaymentId==p.Id).Sum(r=>(decimal?)r.Amount)??0
                    let reserved=(from l in store.Set<CarrierCodLine>() join t in store.Set<CarrierCodTransfer>() on l.TransferId equals t.Id join sibling in store.Set<Shipment>() on l.ShipmentId equals sibling.Id where sibling.OrderId==s.OrderId&&t.Status=="PENDING" select (decimal?)l.Amount).Sum()??0
                    select new FinanceRecordDto{Id=s.Id,Type="SHIPMENT",Code=s.TrackingCode,OrderId=s.OrderId,StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==s.OrderId).Select(i=>i.StoreId).FirstOrDefault(),PaymentMethod="COD",StoreName="GHN",Amount=s.CollectedCodAmount,FeeAmount=matched+reserved,SecondaryAmount=s.CollectedCodAmount-matched-reserved,Status=s.Status,Reference="",Reason="COD đã thu chưa nhận/chưa phân bổ cho yêu cầu khác.",CreatedAt=s.DeliveredAt??p.PaidAt??p.CreatedAt};
            case "CLAIMS":
                return from c in store.Set<CarrierCompensation>() join shipment in store.Set<Shipment>() on c.ShipmentId equals shipment.Id
                       select new FinanceRecordDto { Id=c.Id,Type="CARRIER_CLAIM",Code=shipment.TrackingCode,OrderId=shipment.OrderId,Amount=c.ClaimedAmount,FeeAmount=c.ApprovedAmount??0,SecondaryAmount=c.Status=="PAID"?c.ApprovedAmount??0:0,Status=c.Status,Reference=c.Reference,Reason=c.Reason+"\n"+c.Resolution,CreatedAt=c.CreatedAt };
            case "STORES": case "DEBTS":
                var shops = ShopBalances(at);if (section == "DEBTS") shops = shops.Where(s => s.Debt > 0);
                return shops.Select(s => new FinanceRecordDto { Id = s.StoreId, Type = "SHOP_BALANCE", Code = s.StoreName, OrderId = null, StoreId = s.StoreId, StoreName = s.StoreName, Amount = s.Available, FeeAmount = s.Debt, SecondaryAmount = s.Pending, Status = s.Debt > 0 ? "DEBT" : "AVAILABLE", Reference = "", Reason = "Tiền chờ gồm khoản tạm giữ do tranh chấp.", CreatedAt = at });
            case "SETTLEMENTS":
                return SettlementRecords(at);
            case "CARRIER":
                return store.Set<CarrierReconciliation>().Select(b => new FinanceRecordDto { Id = b.Id, Type = "CARRIER_BATCH", Code = b.Reference, OrderId = null, StoreId = null, StoreName = b.Carrier, Amount = b.CashReceived, FeeAmount = b.FeeOffset, SecondaryAmount = b.Difference, Status = b.Status, Reference = b.BankReference, Reason = b.Note, CreatedAt = b.OccurredAt });
            case "SHIPPING_QUOTES":
                return from fee in ShippingChargeRules.FeesAt(store,at)
                       join shipment in store.Set<Shipment>() on fee.Charge.ShipmentId equals shipment.Id
                       let handedOver=shipment.ShippedAt??shipment.DeliveredAt
                       where fee.At==null && handedOver!=null && handedOver<at
                       select new FinanceRecordDto{Id=fee.Charge.Id,Type="SHIPPING_QUOTE",Code=shipment.TrackingCode,OrderId=shipment.OrderId,
                           StoreId=fee.Charge.StoreId,StoreName=names.Where(n=>n.Id==fee.Charge.StoreId).Select(n=>n.Name).FirstOrDefault()??"",
                           Amount=0,SecondaryAmount=fee.Charge.EstimatedAmount,Status="AWAITING_INVOICE",Reference=fee.Charge.Reference,
                           Reason="Báo giá chưa phải phí GHN thực tế; cần đối chiếu hóa đơn trước khi ghi nhận hoặc thanh toán.",
                           CreatedAt=handedOver!.Value};
            case "CHARGES":
                return from movement in ShippingChargeRules.Movements(store)
                       join shipment in store.Set<Shipment>() on movement.Charge.ShipmentId equals shipment.Id
                       where movement.At!=null && movement.Amount!=0
                       select new FinanceRecordDto{Id=movement.Charge.Id,Type=movement.EventId.ToString(),Code=shipment.TrackingCode,OrderId=shipment.OrderId,
                           StoreId=movement.Charge.StoreId,StoreName=names.Where(n=>n.Id==movement.Charge.StoreId).Select(n=>n.Name).FirstOrDefault()??"",
                           Amount=movement.Amount,SecondaryAmount=movement.Charge.EstimatedAmount,Status="POSTED",Reference=movement.Charge.Reference,
                           Reason=movement.Charge.Kind+": "+movement.Charge.Reason,CreatedAt=movement.At!.Value,
                           PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==shipment.OrderId).Select(p=>p.PaymentMethod).FirstOrDefault()??""};
            case "CARRIER_FEES": case "UNASSIGNED_SHIPPING":
                var charges=ShippingChargeRules.BalancesAt(store,at).Where(b=>b.Fee.At!=null);
                if(section=="CARRIER_FEES")charges=charges.Where(b=>b.Fee.At<=at&&b.Outstanding>0&&store.Set<Shipment>().Any(s=>s.Id==b.Fee.Charge.ShipmentId&&s.Carrier=="GHN"));
                if(section=="UNASSIGNED_SHIPPING")charges=charges.Where(b=>b.Fee.At<=at&&b.Fee.UnassignedCost>0);
                var chargeRows=from balance in charges
                       let f=balance.Fee
                       let c=f.Charge
                       join shipment in store.Set<Shipment>() on c.ShipmentId equals shipment.Id join o in store.Set<Order>() on shipment.OrderId equals o.Id
                       select new FinanceRecordDto { Id = c.Id, Type = c.Kind, Code = shipment.TrackingCode, OrderId = o.Id, StoreId = c.StoreId, StoreName = names.Where(n => n.Id == c.StoreId).Select(n => n.Name).FirstOrDefault() ?? "", Amount = section=="UNASSIGNED_SHIPPING"?f.UnassignedCost:balance.Outstanding, FeeAmount = balance.Paid+balance.Offset, SecondaryAmount = f.Amount, Status = section=="UNASSIGNED_SHIPPING"?"UNASSIGNED":f.CarrierCost>0&&f.CarrierCost==f.Amount ? "CARRIER_ABSORBED" : f.At == null ? "NOT_SHIPPED" : balance.Outstanding<0?"CREDIT_RECEIVABLE":balance.Outstanding==0 ? "PAID" : "PAYABLE", Reference = c.Reference, Reason = c.Payer+": "+c.Reason, PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"", CreatedAt = f.At??c.CreatedAt,Category="",Direction="" };
                return section=="CARRIER_FEES"?chargeRows.Concat(PeriodFeePaymentRecords(at,false)).Concat(CarrierFeeControlRecords(at,false,false)):chargeRows;
            case "WITHDRAWALS":
                return store.Set<ShopWithdrawal>().Select(w => new FinanceRecordDto { Id = w.Id, Type = "SHOP_WITHDRAWAL", Code = "RUT-"+w.Id.ToString().Substring(0,8), OrderId = null, StoreId = w.StoreId, StoreName = names.Where(n => n.Id == w.StoreId).Select(n => n.Name).FirstOrDefault() ?? "", Amount = w.Amount, FeeAmount = 0, SecondaryAmount = w.ActualCashAmount??w.Amount, Status = w.CompletedAt>=at||w.Status=="REJECTED"&&w.ReviewedAt>=at?"PENDING_AT_CUTOFF":w.Status, Reference = w.TransferReference, Reason = w.BankName+" "+w.MaskedAccountNumber+" | "+w.Reason, PaymentMethod="BANK_TRANSFER", CreatedAt = w.CreatedAt });
            case "REFUNDS":
                return from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id join o in store.Set<Order>() on p.OrderId equals o.Id
                       let shop = store.Set<OrderItem>().Where(i => i.OrderId == o.Id).Select(i => i.StoreId).FirstOrDefault()
                       select new FinanceRecordDto { Id = r.Id, Type = r.ReturnStage, Code = o.OrderCode, OrderId = o.Id, StoreId = shop, StoreName = names.Where(n => n.Id == shop).Select(n => n.Name).FirstOrDefault() ?? "", Amount = r.Amount-r.ShippingDeductionAmount, FeeAmount = r.FeeReversal, SecondaryAmount = r.SellerNetReversal, Status = r.ClosedAt>=at||r.CompletedAt>=at?"PENDING_AT_CUTOFF":r.Status, Reference = r.ProviderRefundCode, Reason = r.Reason, PaymentMethod=p.PaymentMethod, CreatedAt = r.CreatedAt };
            case "COMPLAINTS":
                return from c in store.Set<OrderComplaint>() join o in store.Set<Order>() on c.OrderId equals o.Id
                       let shop = store.Set<OrderItem>().Where(i => i.OrderId == o.Id).Select(i => i.StoreId).FirstOrDefault()
                       select new FinanceRecordDto { Id = c.Id, Type = "COMPLAINT", Code = o.OrderCode, OrderId = o.Id, StoreId = shop, StoreName = names.Where(n => n.Id == shop).Select(n => n.Name).FirstOrDefault() ?? "", Amount = 0, FeeAmount = 0, SecondaryAmount = 0, Status = c.Status, Reference = c.Resolution, Reason = c.Subject, CreatedAt = c.CreatedAt };
            case "PAYMENTS":
                return from p in store.Set<Payment>() join o in store.Set<Order>() on p.OrderId equals o.Id
                       let shop = store.Set<OrderItem>().Where(i => i.OrderId == o.Id).Select(i => i.StoreId).FirstOrDefault()
                       let matched = store.Set<PlatformReceipt>().Where(r => r.PaymentId == p.Id).Sum(r => (decimal?)r.Amount) ?? 0
                       select new FinanceRecordDto { Id = p.Id, Type = p.PaymentMethod, Code = o.OrderCode, OrderId = o.Id, StoreId = shop, StoreName = names.Where(n => n.Id == shop).Select(n => n.Name).FirstOrDefault() ?? "", Amount = p.Amount, FeeAmount = matched, SecondaryAmount = p.Amount-matched, Status = p.Status, Reference = p.ProviderReference, Reason = "Thanh toán khách hàng; không đồng nghĩa tiền đã về sàn.", CreatedAt = p.PaidAt ?? p.CreatedAt };
            case "SHIPMENTS":
                return from s in store.Set<Shipment>() join o in store.Set<Order>() on s.OrderId equals o.Id
                       let shop = store.Set<OrderItem>().Where(i => i.OrderId == o.Id).Select(i => i.StoreId).FirstOrDefault()
                       let paid = store.Set<Payment>().Where(p => p.OrderId == o.Id).Select(p => p.Amount).FirstOrDefault()
                       let matched = (from r in store.Set<PlatformReceipt>() join p in store.Set<Payment>() on r.PaymentId equals p.Id where p.OrderId == o.Id select (decimal?)r.Amount).Sum() ?? 0
                       select new FinanceRecordDto { Id = s.Id, Type = "SHIPMENT", Code = s.TrackingCode, OrderId = o.Id, StoreId = shop, StoreName = names.Where(n => n.Id == shop).Select(n => n.Name).FirstOrDefault() ?? "", Amount = s.CollectedCodAmount, FeeAmount = matched, SecondaryAmount = paid, Status = s.Status, Reference = o.OrderCode, Reason = "Tiền thu hộ phải được đối chiếu với chứng từ chuyển về sàn.", CreatedAt = s.DeliveredAt ?? o.CreatedAt };
            case "TRANSACTIONS":
                var internalEntries = from l in store.Set<ShopLedgerEntry>()
                                      select new FinanceRecordDto { Id = l.Id, Type = l.Type, Code = l.Reference, OrderId = l.OrderId, StoreId = l.StoreId, StoreName = names.Where(n => n.Id == l.StoreId).Select(n => n.Name).FirstOrDefault() ?? "", Amount = l.CashAmount != 0 ? l.CashAmount : l.Amount, FeeAmount = l.OffsetAmount, SecondaryAmount = l.CashAmount, Status = "POSTED", Reference = l.Reference, Reason = l.Reason, CreatedAt = l.CreatedAt };
                var receipts = from r in store.Set<PlatformReceipt>() join p in store.Set<Payment>() on r.PaymentId equals p.Id join o in store.Set<Order>() on p.OrderId equals o.Id
                               select new FinanceRecordDto { Id = r.Id, Type = r.Source == "COD" ? "COD_RECEIPT" : "ONLINE_RECEIPT", Code = o.OrderCode, OrderId = o.Id, StoreId = null, StoreName = "", Amount = r.CashAmount, FeeAmount = r.OffsetAmount, SecondaryAmount = r.Amount, Status = "CONFIRMED", Reference = r.Reference, Reason = "Biên nhận khớp thanh toán.", CreatedAt = r.ReceivedAt };
                var refunds = from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id join o in store.Set<Order>() on p.OrderId equals o.Id where r.Status == "COMPLETED" && r.CompletedAt != null
                              select new FinanceRecordDto { Id = r.Id, Type = "REFUND_PAID", Code = o.OrderCode, OrderId = o.Id, StoreId = null, StoreName = "", Amount = -(r.Amount-r.ShippingDeductionAmount), FeeAmount = 0, SecondaryAmount = -(r.Amount-r.ShippingDeductionAmount), Status = "COMPLETED", Reference = r.ProviderRefundCode, Reason = r.Reason, CreatedAt = r.CompletedAt!.Value };
                var legacy = from s in store.Set<SellerSettlement>() join so in store.Set<SellerOrder>() on s.SellerOrderId equals so.Id join o in store.Set<Order>() on so.OrderId equals o.Id where s.Status == "PAID" && s.PaidAt != null
                             select new FinanceRecordDto { Id = s.Id, Type = "LEGACY_SHOP_PAID", Code = o.OrderCode, OrderId = o.Id, StoreId = s.StoreId, StoreName = names.Where(n => n.Id == s.StoreId).Select(n => n.Name).FirstOrDefault() ?? "", Amount = -s.PaidAmount, FeeAmount = 0, SecondaryAmount = -s.PaidAmount, Status = "PAID", Reference = s.TransactionReference, Reason = "Chi trả theo quy trình cũ.", CreatedAt = s.PaidAt!.Value };
                var compensation = from c in store.Set<CarrierCompensation>() join shipment in store.Set<Shipment>() on c.ShipmentId equals shipment.Id
                                   where c.Status=="PAID"&&c.ReceivedAt!=null
                                   select new FinanceRecordDto { Id=c.Id,Type="CARRIER_COMPENSATION",Code=shipment.TrackingCode,OrderId=shipment.OrderId,StoreId=null,StoreName="",Amount=c.ApprovedAmount??0,FeeAmount=0,SecondaryAmount=c.ApprovedAmount??0,Status="RECEIVED_COMPENSATION",Reference=c.BankReference,Reason=c.Resolution,CreatedAt=c.ReceivedAt!.Value };
                return internalEntries.Concat(receipts).Concat(refunds).Concat(legacy).Concat(compensation);
            default: throw new BusinessException("Nhóm tài chính không hợp lệ.");
        }
    }
    private IQueryable<FinanceRecordDto> Filter(string section,FinancePeriod q)
    {
        var (from,end,at) = Range(q);var review=section=="SETTLEMENTS"&&q.Status=="FINANCE_REVIEW";
        var source = review?FinancialReviewRecords(at):RecordsSource(section,at,q.SettledFeesOnly);
        if(section=="COD_SHIPMENTS")source=source.Where(r=>r.SecondaryAmount>0);
        if (section is "COD_SHIPMENTS" or "COD_DEBTS" or "CARRIER_FEES" or "CARRIER_DEBTS" or "CARRIER_FEE_CREDITS" or "UNASSIGNED_SHIPPING" or "SHIPPING_QUOTES" || section=="SETTLEMENTS"&&q.Status=="UNSETTLED" || (section is "WITHDRAWALS" or "REFUNDS")&&(q.Status is "ACTIVE" or "PROCESSING" or "FAILED_OR_UNKNOWN")) source=source.Where(r=>r.CreatedAt<end);
        else if (!review&&section is not ("STORES" or "DEBTS")) source = source.Where(r => r.CreatedAt >= from && r.CreatedAt < end);
        if (!string.IsNullOrWhiteSpace(q.Search)) {
            var search = q.Search.Trim();
            source = source.Where(r => r.Code.Contains(search) || r.StoreName.Contains(search) || r.Reference.Contains(search) || r.Reason.Contains(search)
                ||store.Set<Order>().Any(o=>o.Id==r.OrderId&&(o.RecipientName.Contains(search)||store.Set<User>().Any(u=>u.Id==o.UserId&&u.FullName.Contains(search))))
                ||store.Set<OrderItem>().Any(i=>i.OrderId==r.OrderId&&store.Set<Store>().IgnoreQueryFilters().Any(s=>s.Id==i.StoreId&&s.Name.Contains(search))));
        }
        if (q.StoreId != null) source = section is "PAYMENT_EVENTS" or "ONLINE_PAYMENTS" or "COD_PAYMENTS" or "COMPLETED_REFUNDS"
            ? source.Where(r=>store.Set<OrderItem>().Any(i=>i.OrderId==r.OrderId&&i.StoreId==q.StoreId))
            : source.Where(r => r.StoreId == q.StoreId);
        if(q.Status=="UNSETTLED")source=source.Where(r=>r.Status=="PROTECTION"||r.Status=="RETURN_HOLD"||r.Status=="READY_TO_SETTLE"||r.Status=="WAITING_PAYMENT"||r.Status=="FINANCE_REVIEW");
        else if(q.Status=="ACTIVE")source=source.Where(r=>r.Status=="PENDING"||r.Status=="APPROVED"||r.Status=="PENDING_AT_CUTOFF");
        else if(q.Status=="FAILED_OR_UNKNOWN")source=source.Where(r=>r.Status=="REJECTED"||r.Status=="FAILED"||r.Status=="UNKNOWN"||r.Status!="PAID"&&r.Status!="COMPLETED"&&store.Set<MarketplaceTransfer>().Any(t=>t.SubjectId==r.Id&&(t.Status=="VERIFIED_FAILED"||t.Status=="FAILED"||t.Status=="UNKNOWN")));
        else if(q.Status=="PROCESSING")source=source.Where(r=>r.Status=="APPROVED"||store.Set<MarketplaceTransfer>().Any(t=>t.SubjectId==r.Id&&(t.Status=="PROCESSING"||t.Status=="UNKNOWN")));
        else if (q.Status is not (null or "" or "ALL")) source = source.Where(r => r.Status == q.Status);
        if(q.Direction is not (null or "" or "ALL"))source=source.Where(r=>r.Direction==q.Direction);
        if(q.TransactionType is not (null or "" or "ALL"))source=source.Where(r=>r.Type==q.TransactionType);
        if(q.PaymentMethod is not (null or "" or "ALL"))source=source.Where(r=>r.PaymentMethod==q.PaymentMethod);
        return source;
    }
    public async Task<PageResult<FinanceRecordDto>> RecordsAsync(Guid actor,string section,FinancePeriod q,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);var source = Filter(section,q);var total = await source.CountAsync(ct);
        var rows=await source.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).ThenBy(r=>r.Type).Skip((q.Page-1)*q.PageSize).Take(q.PageSize).ToArrayAsync(ct);
        rows=await EnrichPaymentRecordsAsync(rows,Range(q).AsOf,ct);
        return new(rows.Select(NormalizeSettlementPreview).ToArray(),q.Page,q.PageSize,total);
    }
    public async Task<FinanceShopBalanceDto> ShopAsync(Guid actor,Guid id,FinancePeriod q,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);var (_,_,at) = Range(q);
        return await ShopBalances(at).SingleOrDefaultAsync(s => s.StoreId == id,ct) ?? throw new BusinessException("Không tìm thấy shop.",404);
    }
    public async Task<string> ExportAsync(Guid actor,string section,FinancePeriod q,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);var source = Filter(section,q);
        // Entire filtered result, with an explicit cap instead of silently exporting only one page.
        if (await source.CountAsync(ct) > 50000) throw new BusinessException("Báo cáo vượt 50.000 dòng. Chọn khoảng thời gian nhỏ hơn.",409);
        var rows = (await source.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).ThenBy(r=>r.Type).ToArrayAsync(ct)).Select(NormalizeSettlementPreview);
        static string Cell(string value)
        {
            if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        var b = new StringBuilder("Thời gian,Mã,Loại,Shop,Số tiền,Phí hoặc công nợ,Số tiền liên quan,Trạng thái,Tham chiếu,Nội dung\r\n");
        foreach (var row in rows) b.AppendLine(string.Join(",",new[] { Cell(row.CreatedAt.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss")),Cell(row.Code),Cell(row.Type),Cell(row.StoreName),row.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture),row.FeeAmount.ToString(System.Globalization.CultureInfo.InvariantCulture),row.SecondaryAmount.ToString(System.Globalization.CultureInfo.InvariantCulture),Cell(row.Status),Cell(row.Reference),Cell(row.Reason) }));
        return b.ToString();
    }
}
