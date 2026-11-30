using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task DirectCodReceiptNeedsNoQrOrBankSetupAndAcceptsActualPastReceiptDate()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("DIRECT-COD");
            var day=CommerceRules.VietnamDate(data.Shipment.DeliveredAt!.Value);
            var input=new CarrierCodReceiptInput(Guid.NewGuid(),day,day,60000,[new(data.Shipment.Id,60000)],"BANK-DIRECT-COD",DateTimeOffset.UtcNow.AddDays(-1),true,"Nhận COD theo hợp đồng GHN");
            var id=await f.Ledger.RecordCodReceiptAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            Assert.Equal(id,await f.Ledger.RecordCodReceiptAsync(f.Admin.Id,input,default));db.ChangeTracker.Clear();
            var detail=await f.Ledger.CodAsync(f.Admin.Id,id,default);Assert.Equal("CONFIRMED",detail.Status);Assert.Empty(detail.QrPayload);Assert.Empty(detail.Bank.AccountNumber);
            Assert.Equal(input.ReceivedAt.ToUnixTimeSeconds(),detail.ReceivedAt!.Value.ToUnixTimeSeconds());Assert.Equal(60000,(await db.Set<PlatformReceipt>().SingleAsync()).CashAmount);
            Assert.All(detail.History,h=>Assert.Equal(f.Admin.Id,h.ActorAccountId));
            var receivedDay=CommerceRules.VietnamDate(input.ReceivedAt);
            var receipts=await f.Reports.RecordsAsync(f.Admin.Id,"COD_TRANSFERS",new(receivedDay,receivedDay),default);Assert.Equal("COD_RECEIPT",Assert.Single(receipts.Items).Type);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var outstanding=await f.Reports.RecordsAsync(f.Admin.Id,"COD_SHIPMENTS",new(today,today),default);Assert.Equal(40000,Assert.Single(outstanding.Items).SecondaryAmount);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordCodReceiptAsync(f.Admin.Id,input with{Amount=60001},default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordCodReceiptAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),BankReference="OVER-COD"},default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordCodReceiptAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),Amount=40000,Allocations=[new(data.Shipment.Id,40000)],BankCreditVerified=false},default));db.ChangeTracker.Clear();
            Assert.Single(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Single(await db.Set<CarrierCodTransfer>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task FeePaymentRequiresProofAndPostsSeparateCashOnceWithActualDate()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("FEE-PROOF");
            var fee=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Kind="OUTBOUND",Reference="GHN-FEE",EstimatedAmount=30000,ActualAmount=30000,ActualConfirmedAt=DateTimeOffset.UtcNow.AddDays(-2)};db.Add(fee);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var at=DateTimeOffset.UtcNow.AddDays(-1);
            var input=new CarrierFeePaymentInput(Guid.NewGuid(),day.AddDays(-7),day,20000,"BANK-FEE-PROOF",at,[new(fee.Id,20000)],new("paid.png","image/png",Proof),"Đã chuyển phí GHN riêng",true);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input with{Evidence=null!},default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input with{Evidence=new("bad.png","image/png","not an image"u8.ToArray())},default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordFeePaymentAsync(f.Owner.Id,input,default));db.ChangeTracker.Clear();
            var id=await f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();Assert.Equal(id,await f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input,default));db.ChangeTracker.Clear();
            Assert.Equal(20000,(await db.Set<ShippingCharge>().SingleAsync()).CashPaidAmount);Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            var entry=await db.Set<ShopLedgerEntry>().SingleAsync(e=>e.Type=="CARRIER_CASH");Assert.Equal(-20000,entry.CashAmount);Assert.Equal(at.ToUnixTimeSeconds(),entry.CreatedAt.ToUnixTimeSeconds());
            var proof=await f.Ledger.FeePaymentEvidenceAsync(f.Admin.Id,id,default);Assert.Equal(Proof,proof.Content);
            var detail=await f.Ledger.FeePaymentAsync(f.Admin.Id,id,default);Assert.Equal(f.Admin.Id,detail.ActorAccountId);Assert.Equal(20000,detail.Amount);Assert.Single(detail.Lines);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),BankReference="OVER-FEE"},default));db.ChangeTracker.Clear();
            Assert.Single(await db.Set<CarrierFeePayment>().ToArrayAsync());Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH").ToArrayAsync());
            var period=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(day.AddDays(-1),day.AddDays(-1)),default);Assert.Equal(20000,period.PaidFees);Assert.Equal(10000,period.ClosingFees);
            var payments=await f.Reports.RecordsAsync(f.Admin.Id,"FEE_PAYMENTS",new(day.AddDays(-1),day.AddDays(-1)),default);Assert.Equal(input.BankReference,Assert.Single(payments.Items).Reference);
            var fees=await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",new(day,day),default);Assert.Equal(20000,Assert.Single(fees.Items).FeeAmount);
        });
    }

    [Fact]
    public async Task FeePaymentRollsBackEveryAllocationAndConcurrentPaymentsCannotOverpay()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("FEE-ATOMIC");
            var fee=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Kind="OUTBOUND",Reference="GHN-ATOMIC",ActualAmount=30000,ActualConfirmedAt=DateTimeOffset.UtcNow};db.Add(fee);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var input=new CarrierFeePaymentInput(Guid.NewGuid(),day,day,20000,"BANK-ATOMIC",DateTimeOffset.UtcNow,[new(fee.Id,20000)],new("paid.png","image/png",Proof),"Thanh toán phí GHN kiểm tra đồng thời",true);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input with{Amount=20001,Allocations=[new(fee.Id,20000),new(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"),1)]},default));db.ChangeTracker.Clear();
            Assert.Equal(0,(await db.Set<ShippingCharge>().SingleAsync()).CashPaidAmount);Assert.Empty(await db.Set<CarrierFeePayment>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH").ToArrayAsync());
            async Task<bool> Attempt(CarrierFeePaymentInput value)
            {
                await using var scoped=new ApplicationDbContext(options);
                try{await new Fixture(scoped).Ledger.RecordFeePaymentAsync(f.Admin.Id,value,default);return true;}
                catch(BusinessException){return false;}
                catch(DbUpdateException){return false;}
                catch(Exception ex)when(DatabaseConflicts.IsConcurrency(ex)){return false;}
            }
            var results=await Task.WhenAll(Attempt(input),Attempt(input with{Id=Guid.NewGuid(),BankReference="BANK-ATOMIC-SECOND"}));
            Assert.Single(results,success=>success);db.ChangeTracker.Clear();Assert.Equal(20000,(await db.Set<ShippingCharge>().SingleAsync()).CashPaidAmount);Assert.Single(await db.Set<CarrierFeePayment>().ToArrayAsync());
        });
    }
}
