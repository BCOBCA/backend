using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class FinancialPeriodRules
{
    public static async Task RequireOpenAsync(ICommerceStore store,DateTimeOffset at,CancellationToken ct)
    {
        var day=CommerceRules.VietnamDate(at);var month=new DateOnly(day.Year,day.Month,1);
        if(await store.Set<ClosedFinancePeriod>().AnyAsync(p=>p.Month==month,ct))
            throw new BusinessException("Kỳ tài chính đã khóa. Cần ghi giao dịch điều chỉnh trong kỳ đang mở và liên kết chứng từ gốc.",409);
    }
}
