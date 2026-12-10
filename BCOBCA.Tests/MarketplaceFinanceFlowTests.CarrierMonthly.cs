using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using BCOBCA.BLL.Services;
using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    private static DateOnly CarrierMonth()=>new(CommerceRules.VietnamDate(DateTimeOffset.UtcNow).Year,CommerceRules.VietnamDate(DateTimeOffset.UtcNow).Month,1);
    private static int CarrierDays(DateOnly month)=>CommerceRules.VietnamDate(DateTimeOffset.UtcNow).DayNumber-month.AddDays(3).DayNumber;

    [Fact]
    public async Task CarrierMonthlyLegacyBankWritersCannotReusePaymentsOrSpendUnclosedAccrual()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var current=CarrierMonth();var previous=current.AddMonths(-1);
            var data=await f.Add("MONTH-LEGACY-CAP",CarrierDays(previous));await f.Add("MONTH-LEGACY-CURRENT",0);
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Reference="MONTH-LEGACY-FEE",ActualAmount=30000,ActualConfirmedAt=data.Shipment.DeliveredAt};db.Add(charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(previous,null,100000,30000),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,new(Guid.NewGuid(),previous,current.AddDays(-1),60000,"MONTH-LEGACY-bank",DateTimeOffset.UtcNow,true,"Nhận COD tổng kỳ"),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,new(Guid.NewGuid(),previous,current.AddDays(-1),20000,"MONTH-LEGACY-FEE-BANK",DateTimeOffset.UtcNow,new("paid.png","image/png",Proof),"Trả phí tổng kỳ",true),default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Match(data.Shipment,50000,"MONTH-LEGACY-OVER",50000));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Match(data.Shipment,1000,"MONTH-LEGACY",1000));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.PayChargeAsync(f.Admin.Id,charge.Id,new(20000,"MONTH-LEGACY-FEE-OVER","Không trả vượt nợ đã chốt"),default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.PayChargeAsync(f.Admin.Id,charge.Id,new(1000,"MONTH-LEGACY-FEE-BANK","Không dùng lại chứng từ"),default));db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH").ToArrayAsync());
        });
    }

    [Fact]
    public void CarrierMonthlyCutoffUsesVietnamMidnightAcrossYearBoundary()
    {
        Assert.Equal(new DateTimeOffset(2026,12,31,17,0,0,TimeSpan.Zero),CarrierMonthlyRules.Start(new(2027,1,1)));
        Assert.Equal(new DateOnly(2027,1,1),CarrierMonthlyRules.CurrentMonth(new DateTimeOffset(2026,12,31,17,0,0,TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2026,12,1),CarrierMonthlyRules.CurrentMonth(new DateTimeOffset(2026,12,31,16,59,59,TimeSpan.Zero)));
    }

    [Fact]
    public async Task CarrierMonthlyInvoiceCorrectionPreservesSnapshotAndAccruesOnlyDeltaOnce()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var previous=CarrierMonth().AddMonths(-1);
            var data=await f.Add("MONTH-CORRECTION",CarrierDays(previous));
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Reference="MONTH-CORRECTION",ActualAmount=30000,ActualConfirmedAt=data.Shipment.DeliveredAt};db.Add(charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(previous,null,100000,30000),default);db.ChangeTracker.Clear();
            var input=new ShippingInvoiceAdjustmentInput(Guid.NewGuid(),35000,DateTimeOffset.UtcNow,"INVOICE-CORRECTED","EVIDENCE-MONTH","Điều chỉnh phí sau khi chốt");
            await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,charge.Id,input,default);db.ChangeTracker.Clear();
            await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,charge.Id,input,default);db.ChangeTracker.Clear();
            var position=await f.Reports.CarrierMonthlyPositionAsync(f.Admin.Id,default);
            Assert.Equal(30000,position.ClosedFees);Assert.Equal(5000,position.CurrentFees);Assert.Equal(0,position.PendingFees);Assert.Equal(35000,position.TotalFees);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,charge.Id,input with{CommandId=Guid.NewGuid(),ActualTotal=40000,OccurredAt=data.Shipment.DeliveredAt!.Value},default));db.ChangeTracker.Clear();
            var snapshot=await db.Set<CarrierMonthlyClosing>().SingleAsync();Assert.Equal(30000,snapshot.FeeBalance);snapshot.FeeBalance=0;
            await Assert.ThrowsAsync<BCOBCA.DAL.Repositories.FinancePeriodClosedException>(()=>f.Repo.SaveChangesAsync());
        });
    }

    [Fact]
    public async Task CarrierMonthlyLegacyDeliveryAccruesOnlyOnceAcrossPaymentAttempts()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MONTH-ATTEMPTS",0);
            db.Add(new Payment{OrderId=data.Order.Id,PaymentMethod="COD",Amount=100000,Currency="VND",Status="FAILED"});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var position=await f.Reports.CarrierMonthlyPositionAsync(f.Admin.Id,default);Assert.Equal(100000,position.CurrentCod);Assert.Equal(100000,position.TotalCod);
        });
    }

    [Fact]
    public async Task CarrierMonthlyLateVerifiedCollectionAccruesInCurrentMonthOnce()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var previous=CarrierMonth().AddMonths(-1);
            var data=await f.Add("MONTH-LATE-COD",CarrierDays(previous),paid:false,earnings:false);
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(previous,null,0,0),default);db.ChangeTracker.Clear();
            var at=data.Shipment.DeliveredAt!.Value;
            using var http=new HttpClient(new Handler(r=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code=200,data=new{order_code="MONTH-LATE-COD",shop_id=123,status="delivered",cod_amount=100000,updated_date=at}}),Encoding.UTF8,"application/json")})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            var callback=new GhnCallback(123,"MONTH-LATE-COD","MONTH-LATE-COD","switch_status","delivered",at);
            await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();
            var position=await f.Reports.CarrierMonthlyPositionAsync(f.Admin.Id,default);
            Assert.Equal(0,position.ClosedCod);Assert.Equal(100000,position.CurrentCod);Assert.Equal(0,position.PendingCod);Assert.Equal(100000,position.TotalCod);
            Assert.Single(await db.Set<CarrierCodCollection>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task CarrierMonthlyCarriesOldDebtAddsNextMonthAndKeepsCurrentAccrualSeparate()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var current=CarrierMonth();var oldMonth=current.AddMonths(-2);var previous=current.AddMonths(-1);
            var old=await f.Add("MONTH-OLD",CarrierDays(oldMonth));
            db.Add(new ShippingCharge{ShipmentId=old.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Reference="OLD-INVOICE",ActualAmount=30000,ActualConfirmedAt=old.Shipment.DeliveredAt});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(oldMonth,null,100000,30000),default);db.ChangeTracker.Clear();
            var pastBank=new DateTimeOffset(previous.AddDays(1).ToDateTime(new TimeOnly(12,0)),TimeSpan.FromHours(7));
            var receipt=new CarrierPeriodReceiptInput(Guid.NewGuid(),oldMonth,previous.AddDays(-1),60000,"MONTH-COD-1",pastBank,true,"Nhận một phần kỳ cũ");
            await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,receipt,default);db.ChangeTracker.Clear();
            await f.Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,new(Guid.NewGuid(),oldMonth,previous.AddDays(-1),20000,"MONTH-FEE-1",pastBank,new("paid.png","image/png",Proof),"Trả một phần kỳ cũ",true),default);db.ChangeTracker.Clear();
            var last=await f.Add("MONTH-LAST",CarrierDays(previous));
            db.Add(new ShippingCharge{ShipmentId=last.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Reference="LAST-INVOICE",ActualAmount=25000,ActualConfirmedAt=last.Shipment.DeliveredAt});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Add("MONTH-CURRENT",0);
            var before=await f.Reports.CarrierMonthlyPositionAsync(f.Admin.Id,default);
            Assert.Equal(40000,before.ClosedCod);Assert.Equal(10000,before.ClosedFees);Assert.Equal(100000,before.PendingCod);Assert.Equal(25000,before.PendingFees);Assert.Equal(100000,before.CurrentCod);
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(previous,oldMonth,140000,35000),default);db.ChangeTracker.Clear();
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(previous,oldMonth,140000,35000),default);db.ChangeTracker.Clear();
            Assert.Equal(receipt.Id,await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,receipt,default));db.ChangeTracker.Clear();
            var position=await f.Reports.CarrierMonthlyPositionAsync(f.Admin.Id,default);
            Assert.Equal(140000,position.ClosedCod);Assert.Equal(35000,position.ClosedFees);Assert.Equal(100000,position.CurrentCod);Assert.Equal(0,position.PendingCod);Assert.Equal(240000,position.TotalCod);
            Assert.Equal(2,await db.Set<CarrierMonthlyClosing>().CountAsync());
            var input=new CarrierPeriodReceiptInput(Guid.NewGuid(),previous,current.AddDays(-1),100000,"MONTH-COD-2",DateTimeOffset.UtcNow,true,"Nhận nợ đã chốt");
            await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            position=await f.Reports.CarrierMonthlyPositionAsync(f.Admin.Id,default);Assert.Equal(40000,position.ClosedCod);Assert.Equal(100000,position.CurrentCod);Assert.Equal(140000,position.TotalCod);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),Amount=50000,BankReference="MONTH-OVER"},default));
        });
    }

    [Fact]
    public async Task CarrierMonthlyUsesPartialGhnCollectionsAndActualInvoicesOnceAndExcludesQuotes()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var current=CarrierMonth();
            var data=await f.Add("MONTH-PARTIAL",0,paid:false);var other=await f.Add("MONTH-OTHER",0,paid:false);
            var otherShipment=await db.Set<Shipment>().SingleAsync(s=>s.Id==other.Shipment.Id);otherShipment.Carrier="OTHER";
            db.AddRange(new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=20000,CollectedAt=DateTimeOffset.UtcNow.AddMinutes(-2)},new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=30000,CollectedAt=DateTimeOffset.UtcNow.AddMinutes(-1)},new CarrierCodCollection{ShipmentId=other.Shipment.Id,Amount=99000,CollectedAt=DateTimeOffset.UtcNow.AddMinutes(-1)});
            db.AddRange(new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Reference="estimate:MONTH",EstimatedAmount=80000},new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Kind="RETURN",Reference="MONTH-ACTUAL",ActualAmount=30000,ActualConfirmedAt=DateTimeOffset.UtcNow.AddMinutes(-1)},new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="CARRIER",Reference="MONTH-CARRIER",ActualAmount=15000,ActualConfirmedAt=DateTimeOffset.UtcNow.AddMinutes(-1)});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var position=await f.Reports.CarrierMonthlyPositionAsync(f.Admin.Id,default);
            Assert.Equal(50000,position.CurrentCod);Assert.Equal(30000,position.CurrentFees);Assert.Equal(0,position.ClosedCod);Assert.Equal(0,position.ClosedFees);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,new(Guid.NewGuid(),current.AddMonths(-1),current.AddDays(-1),1000,"NO-CLOSE",DateTimeOffset.UtcNow,true,"Chưa chốt không được thu"),default));
        });
    }

    [Fact]
    public async Task CarrierMonthlyRejectsCurrentMonthWrongRevisionAndBankDatesBeforeClosedCutoff()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var current=CarrierMonth();var previous=current.AddMonths(-1);
            await f.Add("MONTH-VALIDATION",CarrierDays(previous));
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.CloseCarrierMonthAsync(f.Owner.Id,new(previous,null,100000,0),default));
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(current,null,100000,0),default));
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(previous,null,99999,0),default));db.ChangeTracker.Clear();
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(previous,null,100000,0),default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(previous.AddMonths(-1),null,100000,0),default));
            var bank=new DateTimeOffset(current.AddDays(-1).ToDateTime(new TimeOnly(12,0)),TimeSpan.FromHours(7));
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,new(Guid.NewGuid(),previous,current.AddDays(-1),10000,"EARLY-CASH",bank,true,"Không lùi ngày tiền vào tháng đã chốt"),default));
            Assert.Empty(await db.Set<CarrierCodTransfer>().ToArrayAsync());
        });
    }
}
