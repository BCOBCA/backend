using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using BCOBCA.BLL.DTOs;

namespace BCOBCA.Tests;

internal static class TestOrders
{
    public static OrderService Create(ICommerceStore store, IConfiguration config, IFinanceService finance) => new(store, config, finance, new TestShipping(config));

    // Compatibility fixtures for rewards/refund tests representing early completion and
    // affiliate approval persisted by the pre-protection release. New workflows are tested
    // through carrier callbacks, receipt matching and the protection worker separately.
    public static async Task CompleteLegacyAsync(ICommerceStore store,IConfiguration config,IFinanceService finance,Guid admin,Guid id)
    {
        await using var tx = await store.BeginTransactionAsync(default);
        var shipments = await store.Set<Shipment>().Where(s => s.OrderId == id).ToArrayAsync();
        if (shipments.Length == 0)
        {
            var shipment = new Shipment { OrderId = id, Carrier = "GHN", TrackingCode = "TEST-" + id };
            store.Set<Shipment>().Add(shipment);
            shipments = [shipment];
        }
        foreach(var shipment in shipments)
        { shipment.Status = "delivered";shipment.DeliveredAt = DateTimeOffset.UtcNow; }
        var payment=await store.Set<Payment>().SingleAsync(p=>p.OrderId==id);
        if(payment.PaymentMethod=="COD")
        {
            // These compatibility fixtures represent recorded carrier collection, not an
            // admin boolean inventing a customer payment without collection data.
            var amounts=BCOBCA.BLL.Common.CommerceRules.AllocateDiscount(Enumerable.Repeat(payment.Amount,shipments.Length).ToArray(),payment.Amount,2);
            for(var i=0;i<shipments.Length;i++){shipments[i].Carrier="GHN";shipments[i].CollectedCodAmount=amounts[i];}
        }
        await store.SaveChangesAsync(default);
        await Create(store,config,finance).TransitionAsync(admin,id,new OrderStatusRequest("DELIVERED",true),default);
        var order = await store.Set<Order>().SingleAsync(o => o.Id == id);
        order.Status = "COMPLETED";order.CompletedAt = DateTimeOffset.UtcNow;order.SettledAt = order.CompletedAt;
        await store.SaveChangesAsync(default);await tx.CommitAsync(default);
    }

    public static async Task ReloadSettlementsAsync(BCOBCA.DAL.Context.ApplicationDbContext db)
    { foreach(var entry in db.ChangeTracker.Entries<SellerSettlement>().ToArray()) await entry.ReloadAsync(); }

    private sealed class TestShipping(IConfiguration config) : IShippingQuoteService
    {
        public Task<ShippingQuoteResult> QuoteAsync(UserAddress? address, IReadOnlyList<OrderItem> lines, CancellationToken ct)
        {
            var fee = config.GetValue<decimal>("Checkout:ShippingFee");
            if (fee < 0) throw new InvalidOperationException("Test shipping fee must not be negative.");
            IReadOnlyDictionary<Guid, ShippingRate> rates = lines.Select(x => x.StoreId!.Value).Distinct().ToDictionary(id => id, _ => new ShippingRate(fee));
            return Task.FromResult(new ShippingQuoteResult(rates, $"{address?.AddressLine ?? "Test address"}, Phường kiểm thử, Thành phố Hồ Chí Minh"));
        }
    }
}
