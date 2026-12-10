using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;

namespace BCOBCA.BLL.Common;

public static class CarrierCollectionRules
{
    public sealed class CollectionRow
    {
        public Guid Id { get; init; }
        public Guid OrderId { get; init; }
        public decimal Amount { get; init; }
        public DateTimeOffset At { get; init; }
    }

    public sealed class EligiblePayment
    {
        public Payment Payment { get; init; } = null!;
        public DateTimeOffset? CollectedAt { get; init; }
    }

    public static IQueryable<CollectionRow> Rows(ICommerceStore store)=>
        (from c in store.Set<CarrierCodCollection>() join s in store.Set<Shipment>() on c.ShipmentId equals s.Id
         where s.Carrier=="GHN"&&store.Set<Payment>().Any(p=>p.OrderId==s.OrderId&&p.PaymentMethod=="COD")
         select new CollectionRow{Id=c.Id,OrderId=s.OrderId,Amount=c.Amount,At=c.CollectedAt})
        .Concat(from s in store.Set<Shipment>()
            where s.Carrier=="GHN"&&store.Set<Payment>().Any(p=>p.OrderId==s.OrderId&&p.PaymentMethod=="COD")&&s.CollectedCodAmount>0
                &&!store.Set<CarrierCodCollection>().Any(c=>c.ShipmentId==s.Id)
            let collectedAt=store.Set<ShipmentEvent>().Where(e=>e.ShipmentId==s.Id
                &&(e.Status=="delivered"||e.Status=="DELIVERED")
                &&(e.Type=="create"||e.Type=="switch_status"||e.Type=="cod")).Min(e=>(DateTimeOffset?)e.OccurredAt)
            where collectedAt!=null
            select new CollectionRow{Id=s.Id,OrderId=s.OrderId,Amount=s.CollectedCodAmount,At=collectedAt!.Value});

    public static IQueryable<EligiblePayment> EarnedPayments(ICommerceStore store)
    {
        var collections=Rows(store);
        return from p in store.Set<Payment>()
            where p.PaidAt!=null&&(p.Status=="PAID"||p.Status=="PARTIALLY_REFUNDED"||p.Status=="REFUNDED")
            // The first threshold crossing stays fixed when a later shipment reports more COD.
            let collectedAt=collections.Where(c=>c.OrderId==p.OrderId
                &&collections.Where(previous=>previous.OrderId==p.OrderId&&previous.At<=c.At).Sum(previous=>(decimal?)previous.Amount)>=p.Amount)
                .Min(c=>(DateTimeOffset?)c.At)
            where p.PaymentMethod!="COD"||p.Amount==0||collectedAt!=null
            select new EligiblePayment{Payment=p,CollectedAt=collectedAt};
    }
}
