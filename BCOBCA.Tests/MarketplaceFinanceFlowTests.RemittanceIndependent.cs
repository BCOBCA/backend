using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.BLL.Common;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task MatureCodCreditsShopAndAllowsWithdrawalBeforeCarrierRemittance()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("CREDIT-BEFORE-COD");
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var pending=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",new(today.AddDays(-29),today),default);Assert.Equal("READY_TO_SETTLE",Assert.Single(pending.Items).Status);
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();Assert.False(await f.Ledger.SettleOneAsync(default));
            var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(95000,wallet.Summary.AvailableBalance);Assert.Equal(0,wallet.Summary.WaitingFundsBalance);Assert.Equal("AVAILABLE",Assert.Single(wallet.Entries.Items).Status);
            var period=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(today.AddDays(-29),today),default);Assert.Equal(100000,period.ClosingCod);Assert.Equal(0,period.ReceivedCod);Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            var config=await f.Ledger.SettingsAsync(default);
            await f.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,"withdraw-before-cod",new(50000,"Test bank","123456789012","SHOP TEST",config.Revision),default);db.ChangeTracker.Clear();
            wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(45000,wallet.Summary.AvailableBalance);Assert.Equal(50000,wallet.Summary.ReservedBalance);
            await f.Match(data.Shipment,40000,"LATE-PART-COD",40000);db.ChangeTracker.Clear();Assert.False(await f.Ledger.SettleOneAsync(default));
            period=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(today.AddDays(-29),today),default);Assert.Equal(60000,period.ClosingCod);
            await f.Match(data.Shipment,60000,"LATE-REST-COD",60000);db.ChangeTracker.Clear();Assert.False(await f.Ledger.SettleOneAsync(default));
            Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SETTLEMENT_CREDIT").ToArrayAsync());
            wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(45000,wallet.Summary.AvailableBalance);
            pending=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",new(today.AddDays(-29),today),default);Assert.Equal("SETTLED",Assert.Single(pending.Items).Status);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProtectionAndActiveComplaintsStillBlockWithoutAnyCarrierRemittance(bool mature)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("NO-RECEIPT-HOLD",2);
            Guid? complaint=null;
            if(mature){
                complaint=await f.Cases.ComplainAsync(f.Buyer.Id,data.Order.Id,new(null,"Yêu cầu kiểm tra hàng chưa đúng mô tả",[]),default);
                var order=await db.Orders.SingleAsync(o=>o.Id==data.Order.Id);order.DeliveredAt=DateTimeOffset.UtcNow.AddDays(-8);order.ProtectionExpiresAt=order.DeliveredAt.Value.AddDays(7);
                (await db.Shipments.SingleAsync(s=>s.Id==data.Shipment.Id)).DeliveredAt=order.DeliveredAt;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            }
            Assert.False(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var rows=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",new(today.AddDays(-29),today),default);Assert.Equal(mature?"RETURN_HOLD":"PROTECTION",Assert.Single(rows.Items).Status);
            if(complaint!=null){await f.Cases.ResolveComplaintAsync(f.Admin.Id,complaint.Value,new("REJECTED","Đã xác minh, đơn không còn tranh chấp"),default);db.ChangeTracker.Clear();Assert.True(await f.Ledger.SettleOneAsync(default));}
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }
}
