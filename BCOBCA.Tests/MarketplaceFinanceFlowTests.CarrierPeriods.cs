using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task PeriodCodReceiptReducesAggregateDebtAndCashWithoutAssigningAnyShipment()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var from=new DateOnly(today.Year,today.Month,1).AddMonths(-1);var to=from.AddMonths(1).AddDays(-1);
            await f.Add("PERIOD-COD",today.Day+4);var receivedAt=DateTimeOffset.UtcNow;
            var input=new CarrierPeriodReceiptInput(Guid.NewGuid(),from,to,60000,"BANK-PERIOD-COD",receivedAt,true,"Nhận tiền tổng kỳ trước");
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(from,null,100000,0),default);db.ChangeTracker.Clear();
            var id=await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            Assert.Equal(id,await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input,default));db.ChangeTracker.Clear();
            Assert.True((await db.Set<CarrierCodTransfer>().SingleAsync()).IsPeriodReceipt);
            Assert.Empty(await db.Set<CarrierCodLine>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            var period=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(today,today),default);
            Assert.Equal(100000,period.OpeningCod);Assert.Equal(60000,period.ReceivedCod);Assert.Equal(40000,period.ClosingCod);
            var previous=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(from,to),default);Assert.Equal(100000,previous.ClosingCod);Assert.Equal(0,previous.ReceivedCod);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(today,today),default);Assert.Equal(40000,overview.Balances["codReceivable"]);Assert.Equal(60000,overview.Period["cashIncoming"]);
            var cash=await f.Reports.RecordsAsync(f.Admin.Id,"CASH",new(today,today),default);Assert.Equal(60000,Assert.Single(cash.Items).Amount);
            var history=await f.Reports.RecordsAsync(f.Admin.Id,"COD_TRANSFERS",new(today,today),default);Assert.Equal(input.BankReference,Assert.Single(history.Items).Reference);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input with{Amount=60001},default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),BankReference="BANK-PERIOD-OVER"},default));
        });
    }

    [Fact]
    public async Task PeriodFeePaymentReducesAggregatePayableOnceWithoutChangingChargeAllocations()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var from=new DateOnly(today.Year,today.Month,1).AddMonths(-1);var to=from.AddMonths(1).AddDays(-1);
            var data=await f.Add("PERIOD-FEE",today.Day+4);
            var fee=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Kind="OUTBOUND",Reference="PERIOD-FEE-INVOICE",ActualAmount=30000,ActualConfirmedAt=data.Shipment.DeliveredAt};db.Add(fee);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var input=new CarrierPeriodFeeInput(Guid.NewGuid(),from,to,20000,"BANK-PERIOD-FEE",DateTimeOffset.UtcNow,new("paid.png","image/png",Proof),"Trả phí tổng kỳ trước",true);
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(from,null,100000,30000),default);db.ChangeTracker.Clear();
            var id=await f.Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            Assert.Equal(id,await f.Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,input,default));db.ChangeTracker.Clear();
            Assert.True((await db.Set<CarrierFeePayment>().SingleAsync()).IsPeriodPayment);Assert.Equal(0,(await db.Set<ShippingCharge>().SingleAsync()).CashPaidAmount);
            Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH").ToArrayAsync());
            var period=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(today,today),default);Assert.Equal(30000,period.OpeningFees);Assert.Equal(20000,period.PaidFees);Assert.Equal(10000,period.ClosingFees);
            var previous=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(from,to),default);Assert.Equal(30000,previous.ClosingFees);Assert.Equal(0,previous.PaidFees);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(today,today),default);Assert.Equal(10000,overview.Balances["carrierPayable"]);Assert.Equal(20000,overview.Period["cashOutgoing"]);
            Assert.Equal(Proof,(await f.Ledger.FeePaymentEvidenceAsync(f.Admin.Id,id,default)).Content);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),BankReference="BANK-FEE-OVER"},default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),Amount=1,BankPaymentVerified=false},default));
        });
    }

    [Fact]
    public async Task AllocatedAndPeriodReceiptsShareOneOutstandingBalance()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MIXED-PERIOD-COD",CommerceRules.VietnamDate(DateTimeOffset.UtcNow).Day+4);
            var day=CommerceRules.VietnamDate(data.Shipment.DeliveredAt!.Value);var now=DateTimeOffset.UtcNow;
            await f.Ledger.RecordCodReceiptAsync(f.Admin.Id,new(Guid.NewGuid(),day,day,20000,[new(data.Shipment.Id,20000)],"BANK-LINKED",now,true,"Đã nhận theo vận đơn"),default);db.ChangeTracker.Clear();
            var month=new DateOnly(day.Year,day.Month,1);await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(month,null,100000,0),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,new(Guid.NewGuid(),month,month.AddMonths(1).AddDays(-1),30000,"BANK-PERIOD",now,true,"Đã nhận theo kỳ"),default);db.ChangeTracker.Clear();
            var period=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(day,CommerceRules.VietnamDate(now)),default);Assert.Equal(50000,period.ClosingCod);Assert.Equal(50000,period.ReceivedCod);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordCodReceiptAsync(f.Admin.Id,new(Guid.NewGuid(),day,day,60000,[new(data.Shipment.Id,60000)],"BANK-LINKED-OVER",now,true,"Không được nhận vượt nợ tổng"),default));
        });
    }

    [Fact]
    public async Task PeriodCashRequiresAdminAndVerificationAndPreservesClosedHistory()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var from=new DateOnly(today.Year,today.Month,1).AddMonths(-1);var to=from.AddMonths(1).AddDays(-1);
            await f.Add("PERIOD-CLOSED",today.Day+4);
            var input=new CarrierPeriodReceiptInput(Guid.NewGuid(),from,to,20000,"PERIOD-CLOSED-BANK",DateTimeOffset.UtcNow,true,"Ghi nhận tiền kỳ trước");
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodCodReceiptAsync(f.Owner.Id,input,default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input with{BankCreditVerified=false},default));db.ChangeTracker.Clear();
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(from,null,100000,0),default);db.ChangeTracker.Clear();
            await f.Ledger.ClosePeriodAsync(f.Admin.Id,new(from,"CLOSE-PERIOD-CARRIER","Khóa kỳ trước để kiểm tra ngày tiền thực nhận"),default);db.ChangeTracker.Clear();
            var past=new DateTimeOffset(to.ToDateTime(new TimeOnly(12,0)),TimeSpan.FromHours(7));
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input with{ReceivedAt=past},default));db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<CarrierCodTransfer>().ToArrayAsync());
            await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            Assert.Equal(100000,(await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(from,to),default)).ClosingCod);
            Assert.Equal(80000,(await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(today,today),default)).ClosingCod);
        });
    }

    [Fact]
    public async Task PeriodAndAllocatedFeePaymentsCannotConsumeTheSameAggregateDebtTwice()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("PERIOD-FEE-MIXED",CommerceRules.VietnamDate(DateTimeOffset.UtcNow).Day+4);
            var fee=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Kind="OUTBOUND",Reference="PERIOD-FEE-MIXED",ActualAmount=30000,ActualConfirmedAt=data.Shipment.DeliveredAt};db.Add(fee);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(data.Shipment.DeliveredAt!.Value);var now=DateTimeOffset.UtcNow;
            await f.Ledger.RecordFeePaymentAsync(f.Admin.Id,new(Guid.NewGuid(),day,day,5000,"FEE-MIXED-LINKED",now,[new(fee.Id,5000)],new("paid.png","image/png",Proof),"Khoản chi tiết cũ",true),default);db.ChangeTracker.Clear();
            var month=new DateOnly(day.Year,day.Month,1);await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(month,null,100000,30000),default);db.ChangeTracker.Clear();
            var period=new CarrierPeriodFeeInput(Guid.NewGuid(),month,month.AddMonths(1).AddDays(-1),10000,"FEE-MIXED-PERIOD",now,new("paid.png","image/png",Proof),"Trả phí theo kỳ",true);
            await f.Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,period,default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordFeePaymentAsync(f.Admin.Id,new(Guid.NewGuid(),day,day,20000,"FEE-MIXED-OVER",now,[new(fee.Id,20000)],new("paid.png","image/png",Proof),"Không trả vượt nợ tổng",true),default));db.ChangeTracker.Clear();
            async Task<bool> Attempt(string reference){await using var scoped=new ApplicationDbContext(options);try{await new Fixture(scoped).Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,period with{Id=Guid.NewGuid(),BankReference=reference},default);return true;}catch(BusinessException){return false;}catch(DbUpdateException){return false;}catch(Exception e)when(DatabaseConflicts.IsConcurrency(e)){return false;}}
            var results=await Task.WhenAll(Attempt("FEE-MIXED-A"),Attempt("FEE-MIXED-B"));Assert.Single(results,success=>success);db.ChangeTracker.Clear();
            var result=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(day,CommerceRules.VietnamDate(now)),default);Assert.Equal(25000,result.PaidFees);Assert.Equal(5000,result.ClosingFees);
            Assert.Equal(5000,(await db.Set<ShippingCharge>().SingleAsync()).CashPaidAmount);
        });
    }
}
