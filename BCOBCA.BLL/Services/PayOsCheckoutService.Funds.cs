using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PayOsCheckoutService
{
    private async Task RecordBankFactsAsync(CheckoutPayments batch,JsonElement data,CancellationToken ct)
    {
        var received=data.GetProperty("amountPaid").GetDecimal();
        if(received==0)return;
        var paymentIds=batch.Payments.Select(p=>p.Id).ToArray();
        if(await store.Set<PlatformReceipt>().AnyAsync(r=>paymentIds.Contains(r.PaymentId)&&r.Source=="ONLINE"&&r.OnlineBankReceiptId==null,ct))throw new BusinessException("Đã có thực thu online lịch sử chưa liên kết nguồn. Cần admin đối soát trước khi ghi nhận lại.",409);
        if(!data.TryGetProperty("transactions",out var transfers)||transfers.ValueKind!=JsonValueKind.Array||transfers.GetArrayLength()>1000)throw new BusinessException("Cần danh sách giao dịch ngân hàng PayOS để xác minh tiền thực nhận.",503);
        decimal total=0;var references=new HashSet<string>(StringComparer.Ordinal);
        foreach(var transfer in transfers.EnumerateArray())
        {
            if(!transfer.TryGetProperty("amount",out var money)||!money.TryGetDecimal(out var amount)||amount<0||amount>2000000000||decimal.Truncate(amount)!=amount)throw new BusinessException("Số tiền giao dịch PayOS không hợp lệ.",503);
            if(amount==0)continue;
            var reference=PayOsClient.Text(transfer,"reference",150);var at=PayOsClient.ParseTime(PayOsClient.Text(transfer,"transactionDateTime",100));
            if(string.IsNullOrWhiteSpace(reference)||!references.Add(reference)||at.Year<2000||at>DateTimeOffset.UtcNow.AddMinutes(5))throw new BusinessException("Tham chiếu hoặc thời gian ngân hàng PayOS không hợp lệ.",503);
            total+=amount;
            var existing=await store.Set<OnlineBankReceipt>().SingleOrDefaultAsync(r=>r.Provider=="PAYOS"&&r.BankReference==reference,ct);
            if(existing!=null)
            {
                if(existing.CheckoutGroupId!=batch.CheckoutId||existing.UserId!=batch.UserId||existing.Amount!=amount||Math.Abs((existing.BankOccurredAt-at).TotalSeconds)>1)throw new BusinessException("Giao dịch ngân hàng đã được dùng hoặc thay đổi nội dung.",409);
                continue;
            }
            var posted=at;var month=CarrierMonthlyRules.CurrentMonth(at);
            if(await store.Set<ClosedFinancePeriod>().AnyAsync(p=>p.Month==month,ct))posted=DateTimeOffset.UtcNow;
            await FinancialPeriodRules.RequireOpenAsync(store,posted,ct);
            store.Set<OnlineBankReceipt>().Add(new(){PaymentId=batch.Root.Id,UserId=batch.UserId,CheckoutGroupId=batch.CheckoutId,BankReference=reference,Amount=amount,BankOccurredAt=at,PostedAt=posted,EvidenceJson=transfer.GetRawText()});
        }
        if(total!=received)throw new BusinessException("Tổng giao dịch ngân hàng chưa khớp số tiền PayOS báo nhận.",503);
        await store.SaveChangesAsync(ct);
        var recorded=await store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==batch.CheckoutId).SumAsync(r=>r.Amount,ct);
        if(recorded!=received)throw new BusinessException("Cần đối soát số tiền ngân hàng thay đổi; chưa phân bổ hoặc hoàn thêm.",409);
    }

    private async Task<decimal> AvailableBankFundsAsync(CheckoutPayments batch,CancellationToken ct)
    {
        var sources=store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==batch.CheckoutId).Select(r=>r.Id);
        return await store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==batch.CheckoutId).SumAsync(r=>r.Amount,ct)
            -await store.Set<PlatformReceipt>().Where(r=>r.OnlineBankReceiptId!=null&&sources.Contains(r.OnlineBankReceiptId.Value)).SumAsync(r=>r.Amount,ct)
            -await store.Set<Refund>().Where(r=>r.OnlineBankReceiptId!=null&&sources.Contains(r.OnlineBankReceiptId.Value)&&r.Status!="REJECTED").SumAsync(r=>r.Amount,ct);
    }

    private async Task AllocateBankFundsAsync(CheckoutPayments batch,CancellationToken ct)
    {
        foreach(var payment in batch.Payments.Where(p=>p.PaidAt!=null).OrderBy(p=>p.Id))
        {
            var remaining=payment.Amount-await store.Set<PlatformReceipt>().Where(r=>r.PaymentId==payment.Id).SumAsync(r=>r.Amount,ct);
            if(remaining<=0)continue;
            foreach(var source in await store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==batch.CheckoutId).OrderBy(r=>r.BankOccurredAt).ThenBy(r=>r.Id).ToArrayAsync(ct))
            {
                var assigned=await store.Set<PlatformReceipt>().Where(r=>r.OnlineBankReceiptId==source.Id).SumAsync(r=>r.Amount,ct);
                var held=await store.Set<Refund>().Where(r=>r.OnlineBankReceiptId==source.Id&&r.Status!="REJECTED").SumAsync(r=>r.Amount,ct);
                var amount=Math.Min(remaining,Math.Max(0,source.Amount-assigned-held));if(amount<=0)continue;
                store.Set<PlatformReceipt>().Add(new(){PaymentId=payment.Id,OnlineBankReceiptId=source.Id,Source="ONLINE",Reference=$"online-allocation:{source.Id}:{payment.Id}",Amount=amount,CashAmount=amount,ReceivedAt=source.PostedAt,ActorAccountId=null});
                await store.SaveChangesAsync(ct);remaining-=amount;if(remaining==0)break;
            }
            if(remaining>0)throw new BusinessException("Tiền ngân hàng chưa phân bổ không đủ cho nghĩa vụ thanh toán.",409);
        }
    }

    private Task ReserveUnallocatedRefundsAsync(CheckoutPayments batch,CancellationToken ct)
        => OnlineBankFunds.ReserveUnallocatedAsync(store,batch.CheckoutId,batch.UserId,batch.RootOrderId,ct);
}
