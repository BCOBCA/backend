using System.Net;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task OrderFlowExpiredPartialQrKeepsReceiptAndCreatesRefundableObligation()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var id=await OrderFlowQrAsync(db,f,true);
            var at=DateTimeOffset.UtcNow.AddMinutes(-1);using var http=new HttpClient(new OrderFlowMoneyHandler(_=>OrderFlowPayOsResponse(30000,"EXPIRED",at)));
            var service=OrderFlowPayOs(f,http);
            await service.RefreshAsync(f.Buyer.Id,id,default);db.ChangeTracker.Clear();
            var reopened=await service.ReadAsync(f.Buyer.Id,id,default);
            Assert.Equal(30000m,reopened.AmountReceived);
            var refund=await db.Refunds.SingleAsync();Assert.Equal(30000m,refund.Amount);Assert.Equal("PENDING",refund.Status);Assert.Equal("UNALLOCATED_PAYMENT",refund.Mode);
            Assert.Equal("PENDING",await db.Payments.Select(p=>p.Status).SingleAsync());
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id,refund.Id,new("APPROVED","",false,"Đã xác minh tiền thiếu từ phiên đã hủy"),default);db.ChangeTracker.Clear();
            await f.Refunds.CompleteWalletAsync(f.Admin.Id,refund.Id,new("Xác nhận hoàn tiền chưa phân bổ vào ví"),default);db.ChangeTracker.Clear();
            await f.Refunds.CompleteWalletAsync(f.Admin.Id,refund.Id,new("Xác nhận hoàn tiền chưa phân bổ vào ví"),default);db.ChangeTracker.Clear();
            Assert.Equal(30000m,await db.Set<UserWallet>().Select(w=>w.AvailableBalance).SingleAsync());
            Assert.Equal("PENDING",await db.Payments.Select(p=>p.Status).SingleAsync());
            Assert.False(await db.Set<InventoryMovement>().AnyAsync());
        });
    }

    [Fact]
    public async Task OrderFlowPayOsBankCashIsReportedOnceAcrossRepeatedRefresh()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var id=await OrderFlowQrAsync(db,f,false);
            var at=DateTimeOffset.UtcNow.AddMinutes(-1);using var http=new HttpClient(new OrderFlowMoneyHandler(_=>OrderFlowPayOsResponse(100000,"PAID",at)));
            var service=OrderFlowPayOs(f,http);await service.RefreshAsync(f.Buyer.Id,id,default);db.ChangeTracker.Clear();await service.RefreshAsync(f.Buyer.Id,id,default);db.ChangeTracker.Clear();
            var records=(IQueryable<BCOBCA.BLL.DTOs.FinanceRecordDto>)typeof(AdminFinanceService).GetMethod("CashRecords",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.Invoke(f.Reports,null)!;
            Assert.Equal(100000m,await records.Where(r=>r.Direction=="IN").SumAsync(r=>r.Amount));
            Assert.Equal("PAID",await db.Payments.Select(p=>p.Status).SingleAsync());
        });
    }

    private static async Task<Guid> OrderFlowQrAsync(ApplicationDbContext db,Fixture f,bool expired)
    {
        var data=await f.Add("FLOW-QR",0,"PAYOS",false,false);
        var order=await db.Orders.SingleAsync();order.Status="AWAITING_PAYMENT";order.CreatedAt=DateTimeOffset.UtcNow.AddMinutes(expired?-20:-5);order.DeliveredAt=null;order.CompletedAt=null;order.ProtectionExpiresAt=null;
        var shipment=await db.Shipments.SingleAsync();shipment.Status="PENDING";shipment.DeliveredAt=null;shipment.TrackingCode="";
        (await db.Payments.SingleAsync()).ProviderReference="12345";await db.SaveChangesAsync();db.ChangeTracker.Clear();return data.Order.Id;
    }
    private static PayOsCheckoutService OrderFlowPayOs(Fixture f,HttpClient http)=>new(f.Repo,new PayOsClient(http,PayOsClientTests.Config()),new OnlinePaymentService(f.Repo,f.Finance,[],f.Refunds),TestOrders.Create(f.Repo,f.Config,f.Finance));
    private static HttpResponseMessage OrderFlowPayOsResponse(int amount,string status,DateTimeOffset at)=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code="00",data=new{id="flow-link",orderCode=12345,amount=100000,amountPaid=amount,amountRemaining=Math.Max(0,100000-amount),status,transactions=new[]{new{reference="FLOW-BANK-REF",amount,transactionDateTime=at.ToString("O")}}}}))};
    private sealed class OrderFlowMoneyHandler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromResult(respond(request)); }
}
