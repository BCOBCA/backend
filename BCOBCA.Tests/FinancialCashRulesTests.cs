using BCOBCA.BLL.Common;
using Xunit;

namespace BCOBCA.Tests;

public sealed class FinancialCashRulesTests
{
    [Fact]
    public void CashSummaryUsesTheAdminJsonContract()
    {
        var value=new BCOBCA.BLL.DTOs.FinanceCashSummary(100000,79000,21000,4);
        var json=System.Text.Json.JsonSerializer.SerializeToElement(value,new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Equal(4,json.GetProperty("count").GetInt32());
        Assert.Equal(json.GetProperty("incoming").GetDecimal()-json.GetProperty("outgoing").GetDecimal(),json.GetProperty("net").GetDecimal());
    }
    [Fact]
    public void RefundRoundingCarriesEarlierVarianceSoFullActualRefundMatchesOriginalWholeDong()
    {
        decimal books=0,cash=0;var parts=new[]{33333.67m,33333.66m,33333.67m};var expected=new[]{33334m,33333m,33334m};
        for(var i=0;i<parts.Length;i++){var actual=FinancialCashRules.RoundedRefundCash(parts[i],books,cash);Assert.Equal(expected[i],actual);books+=parts[i];cash+=actual;}
        Assert.Equal(100001,books);Assert.Equal(100001,cash);
        Assert.Equal(0,FinancialCashRules.RoundedRefundCash(.33m,0,0));
        Assert.Throws<BusinessException>(()=>FinancialCashRules.RoundedRefundCash(1,1.33m,1.33m));
    }
}
