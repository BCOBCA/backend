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
    [Theory]
    [InlineData(false,false,false)]
    [InlineData(true,false,false)]
    [InlineData(false,true,false)]
    [InlineData(true,true,false)]
    [InlineData(false,true,true)]
    public async Task PayOsOneQrCapturesAllShopsOnceAndRefundsACancelledChild(bool cancelChild,bool webhookCapture,bool interruptedCreation)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var a=await f.Add("PAYOS-SHOP-A",0,"PAYOS",paid:false,earnings:false);var b=await f.Add("PAYOS-SHOP-B",0,"PAYOS",paid:false,earnings:false);
            var group=Guid.NewGuid();using var stop=new CancellationTokenSource();
            foreach(var order in await db.Orders.ToArrayAsync()){order.Status="AWAITING_PAYMENT";order.CreatedAt=DateTimeOffset.UtcNow;order.DeliveredAt=null;order.CompletedAt=null;order.CheckoutGroupId=group;}
            foreach(var shipment in await db.Shipments.ToArrayAsync()){shipment.Status="PENDING";shipment.DeliveredAt=null;shipment.TrackingCode="";}
            await db.SaveChangesAsync();db.ChangeTracker.Clear();long code=0;var creates=0;var received=0;var reference="bank-group-ref";var transactionAmount=0;
            var at=DateTimeOffset.UtcNow.AddSeconds(-1);at=at.AddTicks(-(at.Ticks%10));
            using var http=new HttpClient(new PayOsClientTests.Handler(async request=>{
                if(request.Method==HttpMethod.Post){
                    creates++;using var body=JsonDocument.Parse(await request.Content!.ReadAsStringAsync());code=body.RootElement.GetProperty("orderCode").GetInt64();Assert.Equal(200000,body.RootElement.GetProperty("amount").GetInt64());
                    if(interruptedCreation)stop.Cancel();
                    var data=JsonSerializer.SerializeToElement(new{orderCode=code,amount=200000,currency="VND",paymentLinkId="group-link",status="PENDING",checkoutUrl="https://pay.payos.vn/web/group-link",qrCode="bank-group-qr",description="GROUP",bin="970422",accountNumber="123",accountName="TEST"});
                    return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code="00",data,signature=PayOsClientTests.Signature(data)}))};
                }
                var transfers=new List<object>();
                if(received>=30000)transfers.Add(new{reference="partial-bank-transfer",amount=30000,transactionDateTime=at.AddSeconds(-1).ToString("O")});
                if(received>=200000)transfers.Add(new{reference="bank-group-ref",amount=170000,transactionDateTime=at.ToString("O")});
                if(received>200000)transfers.Add(new{reference="extra-bank-transfer",amount=received-200000,transactionDateTime=at.AddSeconds(1).ToString("O")});
                return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code="00",data=new{id="group-link",orderCode=code,amount=200000,amountPaid=received,amountRemaining=Math.Max(0,200000-received),status=received>=200000?"PAID":"PENDING",transactions=transfers}}))};
            }));
            var client=new PayOsClient(http,PayOsClientTests.Config());var online=new OnlinePaymentService(f.Repo,f.Finance,[],f.Refunds);var payos=new PayOsCheckoutService(f.Repo,client,online,TestOrders.Create(f.Repo,f.Config,f.Finance));
            if(interruptedCreation){
                await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>payos.BeginAsync(f.Buyer.Id,a.Order.Id,stop.Token));db.ChangeTracker.Clear();
                Assert.All(await db.Payments.ToArrayAsync(),p=>Assert.Equal(code.ToString(),p.ProviderReference));
            }
            var first=await payos.BeginAsync(f.Buyer.Id,a.Order.Id,default);db.ChangeTracker.Clear();var second=await payos.BeginAsync(f.Buyer.Id,b.Order.Id,default);db.ChangeTracker.Clear();
            Assert.Equal(first.CheckoutGroupId,second.CheckoutGroupId);Assert.Equal(first.OrderCode,second.OrderCode);Assert.Equal(200000,first.Amount);Assert.Equal(1,creates);Assert.Equal(interruptedCreation?"":"bank-group-qr",first.QrCode);Assert.Equal("",second.QrCode);
            Assert.Equal(interruptedCreation?"":"GROUP",first.Description);
            await Assert.ThrowsAsync<BusinessException>(()=>payos.ReadAsync(Guid.NewGuid(),a.Order.Id,default));
            await Assert.ThrowsAsync<BusinessException>(()=>payos.BeginAsync(Guid.NewGuid(),a.Order.Id,default));Assert.Equal(1,creates);
            await Assert.ThrowsAsync<BusinessException>(()=>TestOrders.Create(f.Repo,f.Config,f.Finance).TransitionAsync(f.Admin.Id,a.Order.Id,new("CONFIRMED"),default));db.ChangeTracker.Clear();
            received=30000;var partial=await payos.RefreshAsync(f.Buyer.Id,a.Order.Id,default);db.ChangeTracker.Clear();
            Assert.Equal("PENDING",partial.Status);Assert.All(await db.Payments.ToArrayAsync(),p=>Assert.Equal("PENDING",p.Status));
            if(cancelChild){(await db.Orders.SingleAsync(o=>o.Id==b.Order.Id)).Status="CANCELLED";await db.SaveChangesAsync();db.ChangeTracker.Clear();}
            string Webhook(string bankReference,decimal amount){
                var data=JsonSerializer.SerializeToElement(new{orderCode=code,amount,currency="VND",paymentLinkId="group-link",reference=bankReference,transactionDateTime=at.ToString("O"),code="00"});
                return JsonSerializer.Serialize(new{code="00",success=true,data,signature=PayOsClientTests.Signature(data)});
            }
            received=200000;
            if(webhookCapture){
                await Assert.ThrowsAsync<BusinessException>(()=>payos.NotifyAsync(Webhook("not-in-provider-history",200000),default));db.ChangeTracker.Clear();Assert.All(await db.Payments.ToArrayAsync(),p=>Assert.Equal("PENDING",p.Status));
                async Task ConcurrentWebhook(){
                    await using var other=new ApplicationDbContext(options);var separate=new Fixture(other);
                    var service=new PayOsCheckoutService(separate.Repo,client,new OnlinePaymentService(separate.Repo,separate.Finance,[],separate.Refunds),TestOrders.Create(separate.Repo,separate.Config,separate.Finance));
                    try{await service.NotifyAsync(Webhook(reference,170000),default);}catch(Exception ex)when(DatabaseConflicts.IsConcurrency(ex)){ }
                }
                await Task.WhenAll(ConcurrentWebhook(),ConcurrentWebhook());db.ChangeTracker.Clear();
                await payos.NotifyAsync(Webhook(reference,170000),default);db.ChangeTracker.Clear();
            }
            else{
                await payos.RefreshAsync(f.Buyer.Id,a.Order.Id,default);db.ChangeTracker.Clear();
            }
            var paid=await payos.ReadAsync(f.Buyer.Id,a.Order.Id,default);Assert.Equal("PAID",paid.Status);Assert.False(paid.CanPay);
            Assert.All(await db.Orders.ToArrayAsync(),o=>Assert.Equal(cancelChild&&o.Id==b.Order.Id?"CANCELLED":"PENDING",o.Status));
            await payos.RefreshAsync(f.Buyer.Id,b.Order.Id,default);db.ChangeTracker.Clear();
            Assert.Equal(2,await db.PaymentTransactions.CountAsync(t=>t.Provider=="PAYOS"&&t.Status=="SUCCESS"));
            Assert.All(await db.PaymentTransactions.Where(t=>t.Provider=="PAYOS"&&t.Status=="SUCCESS").ToArrayAsync(),t=>Assert.Equal("bank-group-ref",t.TransactionCode));
            Assert.Equal(cancelChild?100000:0,await db.Set<UserWalletTransaction>().Where(t=>t.Type=="REFUND_CREDIT").SumAsync(t=>t.Amount));
            Assert.Equal(200000m,await db.Set<PlatformReceipt>().Where(r=>r.OnlineBankReceiptId!=null).SumAsync(r=>r.Amount));Assert.Empty(await db.SellerSettlements.ToArrayAsync());
            received=210000;transactionAmount=10000;reference="extra-bank-transfer";
            await payos.NotifyAsync(Webhook(reference,transactionAmount),default);db.ChangeTracker.Clear();
            Assert.Equal("PAID",(await payos.ReadAsync(f.Buyer.Id,a.Order.Id,default)).Status);
            Assert.Equal(2,await db.PaymentTransactions.CountAsync(t=>t.Provider=="PAYOS"&&t.Status=="SUCCESS"));
            Assert.All(await db.PaymentTransactions.Where(t=>t.Provider=="PAYOS"&&t.Status=="SUCCESS").ToArrayAsync(),t=>Assert.Equal("bank-group-ref",t.TransactionCode));
            Assert.All(await db.Orders.ToArrayAsync(),o=>Assert.False(o.FinanceReviewRequired));Assert.Equal(10000m,await db.Refunds.Where(r=>r.Mode=="UNALLOCATED_PAYMENT"&&r.Status=="PENDING").SumAsync(r=>r.Amount));
        });
    }
}
