using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    private static readonly byte[] Proof = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
    [Fact]
    public async Task CodRequestAndProofDoNotPostCashUntilBankVerificationAndConfirmationIsIdempotent()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COD-QR-REQUEST");
            var bank=await f.Ledger.CarrierBankAsync(f.Admin.Id,default);
            await f.Ledger.ConfigureCarrierBankAsync(f.Admin.Id,new("970436","VCB","1234567890","CONG TY SAN",bank.Revision),default);db.ChangeTracker.Clear();
            bank=await f.Ledger.CarrierBankAsync(f.Admin.Id,default);
            var day=CommerceRules.VietnamDate(data.Shipment.DeliveredAt!.Value);
            var input=new CarrierCodCreate(Guid.NewGuid(),day,day,100000,[new(data.Shipment.Id,100000)],"Yêu cầu chuyển toàn bộ COD trong kỳ",bank.Revision);
            var id=await f.Ledger.CreateCodAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            Assert.Equal(id,await f.Ledger.CreateCodAsync(f.Admin.Id,input,default));
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.False(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var detail=await f.Ledger.CodAsync(f.Admin.Id,id,default);Assert.Contains("QRIBFTTA",detail.QrPayload);Assert.Contains("5406100000",detail.QrPayload);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.CodAsync(f.Owner.Id,id,default));
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ConfirmCodAsync(f.Admin.Id,id,new(100000,"BANK-COD-QR",DateTimeOffset.UtcNow,true,"Đã kiểm tra ngân hàng",detail.Revision),default));db.ChangeTracker.Clear();
            await f.Ledger.AddCodEvidenceAsync(f.Admin.Id,id,new(Guid.NewGuid(),"ghn.png","image/png",Proof,"Ảnh GHN gửi sau khi chuyển",detail.Revision),default);db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());detail=await f.Ledger.CodAsync(f.Admin.Id,id,default);
            var confirm=new CarrierCodConfirm(100000,"BANK-COD-QR",DateTimeOffset.UtcNow,true,"Đã đối chiếu số tiền thực vào tài khoản sàn",detail.Revision);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ConfirmCodAsync(f.Admin.Id,id,confirm with{Amount=99999},default));db.ChangeTracker.Clear();
            await f.Ledger.ConfirmCodAsync(f.Admin.Id,id,confirm,default);db.ChangeTracker.Clear();await f.Ledger.ConfirmCodAsync(f.Admin.Id,id,confirm,default);db.ChangeTracker.Clear();
            var receipt=await db.Set<PlatformReceipt>().SingleAsync();Assert.Equal(100000,receipt.CashAmount);Assert.Equal(0,receipt.OffsetAmount);
            detail=await f.Ledger.CodAsync(f.Admin.Id,id,default);Assert.Equal("CONFIRMED",detail.Status);Assert.Single(detail.Evidence);
            Assert.Equal(new[]{"CREATED","EVIDENCE_ADDED","CONFIRMED"},detail.History.Select(h=>h.Action));Assert.All(detail.History,h=>Assert.Equal(f.Admin.Id,h.ActorAccountId));
            Assert.True(await f.Ledger.SettleOneAsync(default));
        });
    }
    [Fact]
    public void CodQrUsesKnownVietQrVectorAndRejectsUnsafeProofs()
    {
        Assert.Equal("00020101021238580010A000000727012800069704070114190366888899990208QRIBFTTA5303704540725000005802VN62100806HD00126304A938",CarrierCodRules.Payload("970407","19036688889999",2500000,"HD0012"));
        Assert.Throws<BusinessException>(()=>CarrierCodRules.Payload("970407","123",1.5m,"COD1"));
        Assert.Throws<BusinessException>(()=>CarrierCodRules.Evidence("<svg>bad</svg>"u8.ToArray(),"image/png","proof.png"));
    }
    [Fact]
    public async Task PendingCodReservationsCancelWithoutCashAndBankChangesDoNotChangeExistingQr()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COD-RESERVED");
            var bank=await f.Ledger.CarrierBankAsync(f.Admin.Id,default);
            await f.Ledger.ConfigureCarrierBankAsync(f.Admin.Id,new("970436","VCB","1234567890","SAN",bank.Revision),default);db.ChangeTracker.Clear();bank=await f.Ledger.CarrierBankAsync(f.Admin.Id,default);
            var day=CommerceRules.VietnamDate(data.Shipment.DeliveredAt!.Value);
            var input=new CarrierCodCreate(Guid.NewGuid(),day,day,60000,[new(data.Shipment.Id,60000)],"Chuyển COD một phần trong kỳ",bank.Revision);
            await f.Ledger.CreateCodAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.CreateCodAsync(f.Admin.Id,input with{Id=Guid.NewGuid()},default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.CreateCodAsync(f.Owner.Id,input with{Id=Guid.NewGuid(),Amount=40000,Allocations=[new(data.Shipment.Id,40000)]},default));db.ChangeTracker.Clear();
            var old=await f.Ledger.CodAsync(f.Admin.Id,input.Id,default);
            await f.Ledger.ConfigureCarrierBankAsync(f.Admin.Id,new("970407","TCB","999999999","SAN MOI",bank.Revision),default);db.ChangeTracker.Clear();
            var snap=await f.Ledger.CodAsync(f.Admin.Id,input.Id,default);Assert.Equal(old.QrPayload,snap.QrPayload);Assert.Equal("1234567890",snap.Bank.AccountNumber);
            await f.Ledger.ExportCodQrAsync(f.Admin.Id,input.Id,default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.CancelCodAsync(f.Admin.Id,input.Id,new("Hủy với dữ liệu cũ",old.Revision),default));db.ChangeTracker.Clear();
            snap=await f.Ledger.CodAsync(f.Admin.Id,input.Id,default);
            await f.Ledger.CancelCodAsync(f.Admin.Id,input.Id,new("Hủy yêu cầu để lập lại toàn bộ COD",snap.Revision),default);db.ChangeTracker.Clear();
            bank=await f.Ledger.CarrierBankAsync(f.Admin.Id,default);
            await f.Ledger.CreateCodAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),Amount=100000,Allocations=[new(data.Shipment.Id,100000)],BankRevision=bank.Revision},default);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }
    [Fact]
    public async Task CodPeriodIncludesPartialCollectionsAndCarriesFeesAndReceivablesIndependently()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COD-PERIOD");
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var yesterday=today.AddDays(-1);
            var oldAt=new DateTimeOffset(yesterday.ToDateTime(new TimeOnly(10,0)),TimeSpan.FromHours(7)).ToUniversalTime();
            db.AddRange(new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=60000,CollectedAt=oldAt},new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=40000,CollectedAt=DateTimeOffset.UtcNow});
            var fee=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Reference="FEE-PERIOD",ActualAmount=30000,EstimatedAmount=30000,ActualConfirmedAt=oldAt,CreatedAt=oldAt};db.Add(fee);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var p=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(today,today),default);Assert.Equal(60000,p.OpeningCod);Assert.Equal(40000,p.CollectedCod);Assert.Equal(100000,p.ClosingCod);Assert.Equal(30000,p.OpeningFees);
            await f.Match(data.Shipment,50000,"COD-TODAY-HALF",50000);db.ChangeTracker.Clear();
            await f.Ledger.PayChargeAsync(f.Admin.Id,fee.Id,new(10000,"FEE-TODAY-PART","Thanh toán riêng một phần phí GHN"),default);db.ChangeTracker.Clear();
            p=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(today,today),default);Assert.Equal(50000,p.ReceivedCod);Assert.Equal(50000,p.ClosingCod);Assert.Equal(10000,p.PaidFees);Assert.Equal(20000,p.ClosingFees);Assert.Equal(0,p.LegacyCodOffset);
            p=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(yesterday,yesterday),default);Assert.Equal(60000,p.ClosingCod);Assert.Equal(30000,p.ClosingFees);Assert.Equal(0,p.ReceivedCod);Assert.Equal(0,p.PaidFees);
        });
    }
    [Fact]
    public async Task ConcurrentCodRequestsCannotReserveTwiceAndConcurrentConfirmationPostsOnlyOnce()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COD-CONCURRENT");
            var bank=await f.Ledger.CarrierBankAsync(f.Admin.Id,default);
            await f.Ledger.ConfigureCarrierBankAsync(f.Admin.Id,new("970436","VCB","1234567890","SAN",bank.Revision),default);db.ChangeTracker.Clear();bank=await f.Ledger.CarrierBankAsync(f.Admin.Id,default);
            var day=CommerceRules.VietnamDate(data.Shipment.DeliveredAt!.Value);
            var input=new CarrierCodCreate(Guid.NewGuid(),day,day,100000,[new(data.Shipment.Id,100000)],"Yêu cầu toàn bộ COD kiểm tra đồng thời",bank.Revision);
            async Task<bool> Attempt(Func<Fixture,Task> action)
            {
                await using var scoped=new ApplicationDbContext(options);
                try{await action(new Fixture(scoped));return true;}
                catch(BusinessException){return false;}
                catch(Microsoft.EntityFrameworkCore.DbUpdateException){return false;}
                catch(Exception ex) when(DatabaseConflicts.IsConcurrency(ex)){return false;}
            }
            var requests=await Task.WhenAll(Attempt(async scope=>{await scope.Ledger.CreateCodAsync(f.Admin.Id,input,default);}),Attempt(async scope=>{await scope.Ledger.CreateCodAsync(f.Admin.Id,input with{Id=Guid.NewGuid()},default);}));
            Assert.Single(requests,success=>success);db.ChangeTracker.Clear();var transfer=await db.Set<CarrierCodTransfer>().SingleAsync();
            await f.Ledger.AddCodEvidenceAsync(f.Admin.Id,transfer.Id,new(Guid.NewGuid(),"proof.png","image/png",Proof,"Ảnh chuyển khoản để kiểm tra đồng thời",transfer.Revision),default);db.ChangeTracker.Clear();
            var detail=await f.Ledger.CodAsync(f.Admin.Id,transfer.Id,default);
            var confirm=new CarrierCodConfirm(100000,"BANK-COD-CONCURRENT",DateTimeOffset.UtcNow,true,"Đã xác minh đúng tiền thực vào ngân hàng",detail.Revision);
            var results=await Task.WhenAll(Attempt(scope=>scope.Ledger.ConfirmCodAsync(f.Admin.Id,transfer.Id,confirm,default)),Attempt(scope=>scope.Ledger.ConfirmCodAsync(f.Admin.Id,transfer.Id,confirm,default)));
            Assert.Contains(true,results);db.ChangeTracker.Clear();await f.Ledger.ConfirmCodAsync(f.Admin.Id,transfer.Id,confirm,default);
            Assert.Single(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Single(await db.Set<CarrierCodEvent>().Where(e=>e.Action=="CONFIRMED").ToArrayAsync());
        });
    }
}
