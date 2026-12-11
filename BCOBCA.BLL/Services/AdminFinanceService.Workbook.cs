using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    private async Task<byte[]> OverviewWorkbookAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        q=q with {SettledFeesOnly=true,AsOf=Range(q).AsOf,Status="ALL",Page=1};
        var overview=await ReadOverviewAsync(q,ct);var insights=await BuildInsightsAsync(overview,q,ct);
        var at=overview.AsOf.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss zzz");
        var period=$"{q.From:yyyy-MM-dd} – {q.To:yyyy-MM-dd}";var sheets=new List<FinanceWorkbook.Sheet>();
        var summary=new List<object[]> {new object[]{"Báo cáo","Tổng quan tài chính Admin"},new object[]{"Kỳ",period},new object[]{"Dữ liệu đến",at},new object[]{"Xuất lúc",DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss zzz")},new object[]{"Đơn vị","VND"}};
        summary.AddRange(SummaryRows(insights).Select(r=>new object[]{r.Code,r.Amount,at,r.Reason}));
        summary.AddRange(insights.Limitations.Select(note=>new object[]{"Giới hạn dữ liệu",note}));
        summary.Add(new object[]{"Cách ghi nhận","Thanh toán: PaidAt/thu COD; hoàn tiền: CompletedAt; phí sàn: SettledAt (legacy PAID: PaidAt); chi phí: ngày nghĩa vụ; công nợ: lũy kế đến thời điểm báo cáo."});
        sheets.Add(new("Tổng quan",["Chỉ tiêu","Giá trị (VND)","Thời điểm","Ghi chú"],summary));
        var total=0;
        async Task Add(string title,params string[] sections){
            var collected=new List<FinanceRecordDto>();
            foreach(var section in sections){
                var part=await Filter(section,q).OrderBy(r=>r.CreatedAt).ThenBy(r=>r.Id).ThenBy(r=>r.Type).Take(50001-total).ToArrayAsync(ct);
                total+=part.Length;if(total>50000)throw new BusinessException("Báo cáo vượt 50.000 dòng. Chọn khoảng thời gian nhỏ hơn.",409);
                collected.AddRange(part);
            }
            var records=collected.OrderBy(r=>r.CreatedAt).ThenBy(r=>r.Id).ThenBy(r=>r.Type).ToArray();
            records=await EnrichPaymentRecordsAsync(records,overview.AsOf,ct);
            var table=new List<object[]> {new object[]{"BÁO CÁO",title},new object[]{"KỲ",period},new object[]{"DỮ LIỆU ĐẾN",at},new object[]{"ĐƠN VỊ","VND"}};
            table.AddRange(records.Select(NormalizeSettlementPreview).Select(r=>new object[]{r.Type,r.Code,r.OrderId?.ToString()??"",r.StoreName,r.Amount,r.FeeAmount,r.SecondaryAmount,r.Status,r.CreatedAt.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss"),r.Reference,r.Reason,r.PaymentMethod,r.CustomerName,r.RefundedAmount}));
            foreach(var group in records.GroupBy(r=>r.Type))table.Add(new object[]{"TỔNG "+group.Key,"","","",group.Sum(r=>r.Amount)});
            sheets.Add(new(title,["Loại","Mã giao dịch/đơn","ID đơn","Đối tượng","Số tiền (VND)","Phí/điều chỉnh","Số tiền liên quan","Trạng thái","Thời gian UTC+7","Tham chiếu","Nội dung","Phương thức","Khách hàng","Đã hoàn cho đơn"],table));
        }
        await Add("Thanh toán","PAYMENT_EVENTS");
        await Add("Phí và chi phí","ECONOMICS");
        await Add("Đối soát GHN","COD_PAYMENTS","COD_TRANSFERS","CHARGES","FEE_PAYMENTS","COD_DEBTS","CARRIER_FEES");
        await Add("Tài chính cửa hàng","STORES","SETTLEMENTS","SHOP_PAYMENTS","SHOP_HISTORY");
        await Add("Hoàn tiền và công nợ","COMPLETED_REFUNDS","DEBTS");
        await Add("Dòng tiền thực tế","CASH");
        var bytes=FinanceWorkbook.WriteSheets(sheets);
        // Retain the existing export audit; no financial transactions are written.
        ExportAudit(actor,"SUMMARY",q);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return bytes;
    }
}
