using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PayOsCheckoutRequiresConfigurationAndExpiresUnpaidInventoryInFifteenMinutes(bool enabled)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var cart=new Cart{UserId=f.Buyer.Id,CreatedAt=DateTimeOffset.UtcNow,UpdatedAt=DateTimeOffset.UtcNow};
            var address=new UserAddress{UserId=f.Buyer.Id,RecipientName="Buyer",Phone="0901234567",ProvinceCode="79",WardCode="001",AddressLine="Local test"};
            var shop=new Store{OwnerAccountId=f.Owner.Id,StoreType=1,Status=1,Name="PayOS second shop",Slug="payos-second-shop"};
            var product=new Product{StoreId=shop.Id,BrandId=f.Brand.Id,CategoryId=f.Product.CategoryId,Name="PayOS second product",Slug="payos-second-product",SKU="PAYOS-SECOND",BasePrice=100000,Status=1};
            var variant=new ProductVariant{ProductId=product.Id,SKU="PAYOS-SECOND-V",Price=100000,StockQuantity=5,IsActive=true};
            db.AddRange(cart,address,shop,product,variant,
                new CartItem{CartId=cart.Id,ProductId=f.Product.Id,VariantId=f.Variant.Id,Quantity=1,IsSelected=true,CreatedAt=DateTimeOffset.UtcNow},
                new CartItem{CartId=cart.Id,ProductId=product.Id,VariantId=variant.Id,Quantity=1,IsSelected=true,CreatedAt=DateTimeOffset.UtcNow});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var config=new ConfigurationBuilder().AddConfiguration(f.Config).AddConfiguration(PayOsClientTests.Config())
                .AddInMemoryCollection(new Dictionary<string,string?>{["Payments:PayOS:Enabled"]=enabled?"true":"false",["Checkout:ReservationHours"]="24",["Checkout:ShippingFee"]="1000"}).Build();
            var orders=TestOrders.Create(f.Repo,config,new FinanceService(f.Repo,config));var input=new CheckoutRequest(address.Id,"PAYOS",null,"");
            if(!enabled){await Assert.ThrowsAsync<BusinessException>(()=>orders.CheckoutAsync(f.Buyer.Id,"payos-checkout",input,default));Assert.Empty(await db.Orders.ToArrayAsync());return;}
            var result=await orders.CheckoutAsync(f.Buyer.Id,"payos-checkout",input,default);db.ChangeTracker.Clear();
            Assert.All(await db.Orders.ToArrayAsync(),o=>Assert.Equal("AWAITING_PAYMENT",o.Status));
            Assert.Equal(2,await db.Set<CartItem>().CountAsync());
            Assert.Empty((await orders.OrdersAsync(f.Buyer.Id,new(),default)).Items);
            Assert.Equal("PAYOS",result.PaymentMethod);Assert.Equal(2,result.CheckoutOrders!.Count);Assert.All(await db.Payments.ToArrayAsync(),p=>Assert.Equal("PENDING",p.Status));
            foreach(var held in await db.Set<InventoryReservation>().ToArrayAsync())Assert.InRange(held.ExpiresAt-DateTimeOffset.UtcNow,TimeSpan.FromMinutes(14),TimeSpan.FromMinutes(16));
            var replay=await orders.CheckoutAsync(f.Buyer.Id,"payos-checkout",input,default);Assert.Equal(result.Id,replay.Id);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>orders.TransitionAsync(f.Admin.Id,result.Id,new("CONFIRMED"),default));db.ChangeTracker.Clear();
            foreach(var held in await db.Set<InventoryReservation>().ToArrayAsync())held.ExpiresAt=DateTimeOffset.UtcNow.AddSeconds(-1);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(1,await orders.ExpireOneReservationAsync(default));db.ChangeTracker.Clear();Assert.Equal(0,await orders.ExpireOneReservationAsync(default));db.ChangeTracker.Clear();
            Assert.All(await db.Orders.ToArrayAsync(),o=>Assert.Equal("CANCELLED",o.Status));Assert.All(await db.Set<InventoryReservation>().ToArrayAsync(),r=>Assert.Equal("RELEASED",r.Status));
            Assert.Empty(await db.PaymentTransactions.ToArrayAsync());Assert.Empty(await db.SellerSettlements.ToArrayAsync());
        });
    }
}
