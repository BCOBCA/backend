using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    private static FinancePeriod CurrentPeriod() { var day=DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);return new(day.AddDays(-1),day); }

    [Fact]
    public async Task ProtectionCompletionCreditsShopWithoutInventingCarrierCash()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COMPLETED-WAITING-MONEY");
            Assert.True(await f.Ledger.CompleteLegacyDeliveryOneAsync(default));db.ChangeTracker.Clear();Assert.False(await f.Ledger.CompleteLegacyDeliveryOneAsync(default));
            var order=await db.Orders.AsNoTracking().SingleAsync();Assert.Equal("COMPLETED",order.Status);Assert.NotNull(order.CompletedAt);Assert.Null(order.SettledAt);
            Assert.True(await f.Ledger.SettleOneAsync(default));Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SETTLEMENT_CREDIT").ToArrayAsync());
            var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(95000,wallet.Summary.AvailableBalance);Assert.Equal(0,wallet.Summary.WaitingFundsBalance);
            await f.Match(data.Shipment,100000,"LATE-AFTER-COMPLETION",100000);db.ChangeTracker.Clear();Assert.False(await f.Ledger.SettleOneAsync(default));Assert.Equal(95000,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.AvailableBalance);
        });
    }

    [Fact]
    public async Task OnlineShippingInvoiceIsPaidSeparatelyWithoutReducingCodRemittance()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var online=await f.Add("ONLINE-OFFSET",3,"ONLINE");var cod=await f.Add("COD-OFFSET");
            var fee=await f.Ledger.RecordChargeAsync(f.Admin.Id,new(online.Shipment.Id,"OUTBOUND","PLATFORM",30000,30000,"ONLINE-SHIPPING-INVOICE","Hóa đơn phí giao đơn online, không thu tiền hàng lần nữa"),default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Match(cod.Shipment,100000,"REJECT-COD-NETTING",70000,[fee]));db.ChangeTracker.Clear();
            await f.Match(cod.Shipment,100000,"COD-GROSS-REMITTANCE",100000);db.ChangeTracker.Clear();
            Assert.Equal(cod.Payment.Id,(await db.Set<PlatformReceipt>().SingleAsync()).PaymentId);Assert.Equal(100000,await db.Set<PlatformReceipt>().SumAsync(r=>r.CashAmount));
            Assert.Equal(30000,(await f.Reports.OverviewAsync(f.Admin.Id,CurrentPeriod(),default)).Balances["carrierPayable"]);
            await f.Ledger.PayChargeAsync(f.Admin.Id,fee,new(30000,"BANK-ONLINE-FEE","Chuyển riêng phí vận chuyển đơn online"),default);db.ChangeTracker.Clear();
            Assert.True(await f.Ledger.SettleOneAsync(default));Assert.False(await f.Ledger.SettleOneAsync(default));
            Assert.Equal(0,(await db.Shipments.SingleAsync(s=>s.Id==online.Shipment.Id)).CollectedCodAmount);Assert.Null((await db.Orders.SingleAsync(o=>o.Id==online.Order.Id)).SettledAt);
        });
    }

    [Fact]
    public async Task CompensationIsSeparateFromCodCustomerRefundAndShopCreditUntilActualReceipt()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("CARRIER-DAMAGE");
            var id=await f.Ledger.ClaimAsync(f.Admin.Id,new(data.Shipment.Id,"DAMAGE-CLAIM-1",100000,"Vận chuyển xác minh hàng bị hư hỏng"),default);db.ChangeTracker.Clear();
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,CurrentPeriod(),default)).Period["compensationReceived"]);
            await f.Ledger.DecideClaimAsync(f.Admin.Id,id,new("APPROVED",80000,"Đã có kết quả chấp nhận bồi thường"),default);db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
            Assert.Equal(80000,(await f.Reports.OverviewAsync(f.Admin.Id,CurrentPeriod(),default)).Balances["compensationPending"]);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.DecideClaimAsync(f.Owner.Id,id,new("PAID",80000,"Thử truy cập trái quyền","WRONG-ACTOR"),default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.DecideClaimAsync(f.Admin.Id,id,new("PAID",100000,"Chứng từ số tiền không đúng","WRONG-AMOUNT"),default));db.ChangeTracker.Clear();
            var decision=new CarrierClaimDecision("PAID",80000,"Đã đối chiếu tiền bồi thường vào ngân hàng","BANK-COMPENSATION",DateTimeOffset.UtcNow,new("compensation.png","image/png",Proof),true,80000);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.DecideClaimAsync(f.Admin.Id,id,decision with{Evidence=null},default));db.ChangeTracker.Clear();
            await f.Ledger.DecideClaimAsync(f.Admin.Id,id,decision,default);db.ChangeTracker.Clear();await f.Ledger.DecideClaimAsync(f.Admin.Id,id,decision,default);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,CurrentPeriod(),default);Assert.Equal(80000,overview.Period["compensationReceived"]);Assert.Equal(80000,overview.Daily.Sum(d=>d.CashReceived));Assert.Equal(0,overview.Balances["compensationPending"]);Assert.Equal(0,overview.Balances["shopAvailable"]);
            Assert.Equal("PAID",(await db.Set<CarrierCompensation>().SingleAsync()).Status);Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"TRANSACTIONS",CurrentPeriod(),default)).Items,r=>r.Type=="CARRIER_COMPENSATION");
        });
    }

    [Fact]
    public async Task CarrierDifferenceDoesNotPostAndFullFeeRemainsPayableRegardlessOfCod()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("CARRIER-FEES-EXCEED");
            var absorbed=await f.Ledger.RecordChargeAsync(f.Admin.Id,new(data.Shipment.Id,"SURCHARGE","CARRIER",30000,30000,"CARRIER-ABSORBED","Vận chuyển xác nhận tự chịu phụ phí"),default);db.ChangeTracker.Clear();
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,CurrentPeriod(),default)).Balances["carrierPayable"]);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Match(data.Shipment,100000,"BAD-ABSORBED-OFFSET",70000,[absorbed]));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.PayChargeAsync(f.Admin.Id,absorbed,new(30000,"BAD-ABSORBED-PAY","Không chi tiền sàn cho phí carrier tự chịu"),default));db.ChangeTracker.Clear();
            var fee=await f.Ledger.RecordChargeAsync(f.Admin.Id,new(data.Shipment.Id,"OUTBOUND","PLATFORM",120000,120000,"CARRIER-HIGH-FEE","Hóa đơn phí giao và phụ phí thực tế"),default);db.ChangeTracker.Clear();
            await f.Match(data.Shipment,100000,"DIFFERENCE-BATCH",1);db.ChangeTracker.Clear();
            Assert.Equal("EXCEPTION",(await db.Set<CarrierReconciliation>().SingleAsync()).Status);Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Equal(0,(await db.Set<ShippingCharge>().SingleAsync(c=>c.Id==fee)).OffsetAmount);
            await f.Match(data.Shipment,100000,"MATCHED-GROSS-COD",100000);db.ChangeTracker.Clear();
            var charge=await db.Set<ShippingCharge>().SingleAsync(c=>c.Id==fee);Assert.Equal(0,charge.OffsetAmount);Assert.Equal(0,charge.CashPaidAmount);
            var receipt=await db.Set<PlatformReceipt>().SingleAsync();Assert.Equal(100000,receipt.Amount);Assert.Equal(100000,receipt.CashAmount);Assert.Equal(0,receipt.OffsetAmount);
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,CurrentPeriod(),default);Assert.Equal(120000,overview.Balances["carrierPayable"]);Assert.Equal(95000,overview.Balances["shopAvailable"]);Assert.Equal(0,overview.Period["carrierCashPaid"]);
            await f.Ledger.PayChargeAsync(f.Admin.Id,fee,new(120000,"BANK-FEE-REMAINDER","Đã chuyển khoản đúng phần phí còn lại"),default);db.ChangeTracker.Clear();
            overview=await f.Reports.OverviewAsync(f.Admin.Id,CurrentPeriod(),default);Assert.Equal(0,overview.Balances["carrierPayable"]);Assert.Equal(120000,overview.Period["carrierCashPaid"]);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.PayChargeAsync(f.Admin.Id,fee,new(1,"OVERPAID-FEE","Không được chi lại phí đã trả đủ"),default));
        });
    }

    [Fact]
    public async Task ReportsUseAllRowsBeforePagingAndHistoricalBalancesExcludeLaterEntries()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var today=CurrentPeriod().To;var yesterday=today.AddDays(-1);var historical=new DateTimeOffset(yesterday.ToDateTime(new TimeOnly(12,0)),TimeSpan.FromHours(7)).ToUniversalTime();
            for(var i=0;i<24;i++)db.Add(new ShopLedgerEntry{StoreId=f.Shop.Id,Type="SETTLEMENT_CREDIT",Reference="=report-"+i,Amount=100,CreatedAt=i<10?historical:DateTimeOffset.UtcNow,Reason="Immutable report fixture"});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var page=await f.Reports.RecordsAsync(f.Admin.Id,"TRANSACTIONS",CurrentPeriod(),default);Assert.Equal(24,page.TotalItems);Assert.Equal(10,page.Items.Count);
            var old=await f.Reports.ShopAsync(f.Admin.Id,f.Shop.Id,new(yesterday,yesterday),default);Assert.Equal(1000,old.Available);
            var current=await f.Reports.ShopAsync(f.Admin.Id,f.Shop.Id,CurrentPeriod(),default);Assert.Equal(2400,current.Available);
            var csv=await f.Reports.ExportAsync(f.Admin.Id,"TRANSACTIONS",CurrentPeriod(),default);Assert.Contains("'=report-23",csv);Assert.Equal(25,csv.Split('\n',StringSplitOptions.RemoveEmptyEntries).Length);
            Assert.Equal(0,(await f.Reports.RecordsAsync(f.Admin.Id,"TRANSACTIONS",CurrentPeriod() with {Search="absent-reference"},default)).TotalItems);
        });
    }
}
