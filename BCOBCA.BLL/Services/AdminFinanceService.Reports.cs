using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    public async Task<byte[]> WorkbookAsync(Guid actor,string section,FinancePeriod q,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);
        if(section=="SUMMARY"||section=="OPERATIONS"){
            return await OverviewWorkbookAsync(actor,q,ct);
        }
        await using var tx=await store.BeginTransactionAsync(ct);
        if(section=="STORES"){
            var portfolio=PortfolioSource(q);if(await portfolio.CountAsync(ct)>50000)throw new BusinessException("Báo cáo vượt 50.000 cửa hàng.",409);
            var shops=await portfolio.ToArrayAsync(ct);
            var file=FinanceWorkbook.WriteTable(["Cửa hàng","Doanh số","Voucher shop","Phí sàn","Shop được hưởng","Chờ quyết toán","Khả dụng","Đóng băng","Đang yêu cầu rút","Đã thanh toán lũy kế","Công nợ cần thu hồi","Thời điểm chốt","Quyết toán vào ví trong kỳ","Chuyển khoản trong kỳ"],shops.Select(s=>new object[]{s.StoreName,s.Sales,s.ShopDiscount,s.PlatformFee,s.Entitlement,s.Pending,s.Available,s.Frozen,s.Reserved,s.Paid,s.Debt,s.AsOf.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss"),s.SettledInPeriod,s.PaidInPeriod}));
            ExportAudit(actor,section,q);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return file;
        }
        var source=Filter(section,q);
        if(await source.CountAsync(ct)>50000)throw new BusinessException("Báo cáo vượt 50.000 dòng. Chọn khoảng thời gian nhỏ hơn.",409);
        var records=await source.OrderByDescending(r=>r.CreatedAt).ThenBy(r=>r.Id).ThenBy(r=>r.Type).ToArrayAsync(ct);
        records=await EnrichPaymentRecordsAsync(records,Range(q).AsOf,ct);
        var workbook=FinanceWorkbook.Write(records.Select(NormalizeSettlementPreview));
        ExportAudit(actor,section,q);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return workbook;
    }

    private void ExportAudit(Guid actor,string section,FinancePeriod q)=>store.Set<AuditLog>().Add(new(){AccountId=actor,Action="FINANCE_EXPORT",EntityType="FinanceReport",CreatedAt=DateTimeOffset.UtcNow,Details=System.Text.Json.JsonSerializer.Serialize(new{section,q.From,q.To,q.StoreId,q.PaymentMethod,q.Search,q.Status})});

    public async Task<PageResult<FinanceRecordDto>> SummaryReportAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        var summary=await InsightsAsync(actor,q,ct);var rows=SummaryRows(summary);
        return new(rows.Skip((q.Page-1)*q.PageSize).Take(q.PageSize).ToArray(),q.Page,q.PageSize,rows.Length);
    }

    private static FinanceRecordDto[] SummaryRows(FinanceInsightsDto s)
    {
        var p=s.Overview.Period;var b=s.Overview.Balances;var f=s.Performance;
        (string Key,string Label,decimal Amount)[] metrics=[
            ("customerPaid","Khách đã thanh toán có bằng chứng",p["customerPaid"]),("onlinePaid","Khách thanh toán online",p["onlinePaid"]),("codCollected","GHN đã thu hộ",p["codCollected"]),
            ("refundPaid","Đã hoàn khách trong kỳ",p["refundPaid"]),("customerPaidNet","Thanh toán sau hoàn tiền",p["customerPaidNet"]),
            ("cashIncoming","Tiền thực thu",p["cashIncoming"]),("cashOutgoing","Tiền thực chi",p["cashOutgoing"]),("cashNet","Thu trừ chi",p["cashNet"]),
            ("revenueRecognized","Phí sàn đã quyết toán",f.RevenueRecognized),("revenueAdjustments","Điều chỉnh phí sàn",f.RevenueAdjustments),("revenueNet","Phí sàn sau điều chỉnh",f.RevenueNet),
            ("voucherCost","Chi phí voucher sàn",f.VoucherCost),("shippingCost","Vận chuyển sàn chịu",f.ShippingCost),("affiliateCost","Chi phí Affiliate",f.AffiliateCost),
            ("totalRecordedCost","Tổng chi phí đã ghi nhận",f.TotalRecordedCost),("operatingResult","Chênh lệch phí sàn và chi phí",f.OperatingResult),
            ("shopSettled","Đã quyết toán vào ví cửa hàng trong kỳ",p["shopSettled"]),("shopPaid","Đã chuyển khoản cho cửa hàng trong kỳ",p["shopPaid"]),("shopPending","Chờ quyết toán tại thời điểm báo cáo",b["shopPending"]),
            ("withdrawalReserved","Đang giữ cho rút tiền",b["withdrawalReserved"]),("shopDisputed","Đóng băng / tranh chấp",b["shopDisputed"]),
            ("openingCodReceivable","COD phải thu đầu kỳ",b["openingCodReceivable"]),("codMatchedGross","COD đã nhận trong kỳ",p["codMatchedGross"]),("codReceivable","COD còn phải thu GHN",b["codReceivable"]),
            ("openingCarrierPayable","Phí GHN phải trả đầu kỳ",b["openingCarrierPayable"]),("shippingTotal","Phí GHN phát sinh",p["shippingTotal"]),("carrierCashPaid","Tiền trả GHN trong kỳ",p["carrierCashPaid"]),("carrierFeesOffset","Phí cấn trừ COD",p["carrierFeesOffset"]),
            ("carrierPayable","Phí vận chuyển còn phải trả",b["carrierPayable"]),("refundPending","Hoàn tiền còn phải trả",b["refundPending"]),("shopDebt","Công nợ cần thu hồi từ shop",b["shopDebt"])
        ];
        return metrics.Select(m=>new FinanceRecordDto{Type=m.Key,Code=m.Label,Category="SUMMARY",Amount=m.Amount,Status="AS_OF",CreatedAt=s.Overview.AsOf,Reason="Phát sinh theo kỳ; số dư chốt đến thời điểm báo cáo. Chi phí chưa được hỗ trợ không được tự giả định bằng 0."}).ToArray();
    }
}
