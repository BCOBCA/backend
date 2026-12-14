using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace BCOBCA.DAL.Repositories;

public sealed class FinancePeriodClosedException : InvalidOperationException
{
    public FinancePeriodClosedException():base("Closed financial history requires a linked adjustment in an open period.") { }
}

internal static class FinancePeriodGuard
{
    private static readonly Dictionary<Type,string> Movements=new()
    {
        [typeof(ShippingChargeEvent)]="OccurredAt",[typeof(ShopLedgerEntry)]="CreatedAt",[typeof(PlatformReceipt)]="ReceivedAt",
        [typeof(CarrierCodCollection)]="CollectedAt",[typeof(AffiliateWalletTransaction)]="CreatedAt",
        [typeof(UserWalletTransaction)]="CreatedAt",[typeof(AffiliateWalletTransfer)]="CreatedAt",[typeof(OnlineBankReceipt)]="PostedAt",
        [typeof(SettlementRefundAllocation)]="CreatedAt",[typeof(SellerSettlementRecovery)]="CreatedAt",
        [typeof(CarrierChargeAllocation)]="OccurredAt",[typeof(CarrierFeePayment)]="PaidAt",[typeof(PlatformWalletEntry)]="CreatedAt",[typeof(PlatformWalletCashReceipt)]="CreatedAt"
    };
    private static readonly HashSet<Type> MutableFinancial=new()
    {
        typeof(Payment),typeof(Refund),typeof(MarketplaceTransfer),typeof(CarrierCompensation),typeof(AffiliateWithdrawal),
        typeof(SellerSettlement),typeof(ShippingCharge),typeof(Order),typeof(Shipment),typeof(ShipmentEvent),typeof(ShopWithdrawal),typeof(ClosedFinancePeriod),typeof(CarrierMonthlyClosing),typeof(CarrierCodTransfer)
    };

    public static bool HasWrites(ApplicationDbContext db)
    {
        db.ChangeTracker.DetectChanges();
        return db.ChangeTracker.Entries().Any(e=>e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
            &&(Movements.ContainsKey(e.Metadata.ClrType)||MutableFinancial.Contains(e.Metadata.ClrType)));
    }

    public static async Task ValidateAsync(ApplicationDbContext db,CancellationToken ct)
    {
        // Writers share a row lock; closing updates this same row exclusively.
        // A stale serializable snapshot retries instead of missing a recent close.
        await db.Set<MarketplaceFinanceConfiguration>().FromSqlInterpolated(
            $"SELECT * FROM \"MarketplaceFinanceConfigurations\" WHERE \"Id\" = {MarketplaceFinanceConfiguration.SingletonId} FOR SHARE")
            .AsNoTracking().ToArrayAsync(ct);
        var closed=(await db.Set<ClosedFinancePeriod>().AsNoTracking().Select(p=>p.Month).ToArrayAsync(ct)).ToHashSet();
        var writes=db.ChangeTracker.Entries().Where(e=>e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        foreach(var e in writes)
        {
            var type=e.Metadata.ClrType;
            if(e.State==EntityState.Deleted&&MutableFinancial.Contains(type))throw new FinancePeriodClosedException();
            if(type==typeof(ClosedFinancePeriod)&&e.State!=EntityState.Added)throw new FinancePeriodClosedException();
            if(type==typeof(CarrierMonthlyClosing)&&e.State!=EntityState.Added)throw new FinancePeriodClosedException();
            if(e.Entity is Order postingOrder&&Changed(e,"DeliveryPostedAt")
                &&(postingOrder.DeliveryPostedAt!=null||e.State!=EntityState.Added&&Date(e,"DeliveryPostedAt",true)!=null)
                &&!await IsFirstLateDeliveryOrderAsync(db,e,closed,ct))throw new FinancePeriodClosedException();
            if(e.Entity is CarrierCodTransfer transfer&&(transfer.IsPeriodReceipt||e.State!=EntityState.Added&&e.OriginalValues.GetValue<bool>("IsPeriodReceipt"))){
                if(e.State!=EntityState.Added||transfer.Status!="CONFIRMED"||transfer.ReceivedAt==null)throw new FinancePeriodClosedException();
                Check(closed,transfer.ReceivedAt.Value);continue;
            }
            if(Movements.TryGetValue(type,out var field))
            {
                if(e.State!=EntityState.Added)throw new FinancePeriodClosedException();
                // Private baseline conversion preserves the already reported legacy
                // projection atomically; it is not a newly discovered old invoice.
                if(e.Entity is ShippingChargeEvent{Kind:"BASELINE",Cause:"HISTORICAL_BASELINE"} baseline)
                {await ValidateBaselineAsync(db,baseline,ct);continue;}
                if(e.Entity is CarrierCodCollection collection&&IsClosed(closed,collection.CollectedAt)
                    &&await IsLegacyCollectionCopyAsync(db,collection,ct))continue;
                Check(closed,Date(e,field,false));continue;
            }
            if(closed.Count==0)continue;
            if(e.Entity is Payment)
            {
                if(e.State==EntityState.Modified&&PaymentEvent(e,true)==PaymentEvent(e,false))continue;
                if(PaymentEvent(e,false).Paid)Check(closed,Date(e,"PaidAt",false));
                if(e.State!=EntityState.Added&&PaymentEvent(e,true).Paid)Check(closed,Date(e,"PaidAt",true));
            }
            else if(e.Entity is Refund)CheckStatusEvent(e,"COMPLETED","CompletedAt",closed);
            else if(e.Entity is MarketplaceTransfer)CheckStatusEvent(e,"SUCCEEDED","ExecutedAt",closed);
            else if(e.Entity is CarrierCompensation)CheckStatusEvent(e,"PAID","ReceivedAt",closed);
            else if(e.Entity is AffiliateWithdrawal)CheckStatusEvent(e,"PAID","ProcessedAt",closed);
            else if(e.Entity is ShopWithdrawal)CheckStatusEvent(e,"PAID","CompletedAt",closed);
            else if(e.Entity is Order changedOrder&&(Changed(e,"DeliveredAt","DeliveryPostedAt","PlatformFeeRateSnapshot","ShippingFee","ShippingDiscountAmount")
                ||e.State==EntityState.Modified&&e.Property("FinanceReviewRequired").IsModified&&!changedOrder.FinanceReviewRequired))
            {
                if(!await IsFirstLateDeliveryOrderAsync(db,e,closed,ct))
                {CheckBoth(e,"DeliveredAt",closed);foreach(var date in await db.Set<Shipment>().Where(s=>s.OrderId==changedOrder.Id).Select(s=>s.ShippedAt).ToArrayAsync(ct))Check(closed,date);}
            }
            else if(e.Entity is Shipment&&Changed(e,"ShippedAt","DeliveredAt","CollectedCodAmount","OrderId","Carrier")){
                if(!await IsJournalBackedCollectionUpdateAsync(db,e,ct)&&!await IsFirstLateDeliveryShipmentAsync(db,e,closed,ct))
                {CheckBoth(e,"ShippedAt",closed);CheckBoth(e,"DeliveredAt",closed);}
            }
            else if(e.Entity is ShipmentEvent&&Changed(e,"OccurredAt","Type","Status","ShipmentId"))CheckBoth(e,"OccurredAt",closed);
            else if(e.Entity is SellerSettlement settlement&&Changed(e,"FeeAmount","GrossAmount","NetAmount","PlatformVoucherSubsidy"))
            {
                var delivery=await (from seller in db.Set<SellerOrder>() join order in db.Set<Order>() on seller.OrderId equals order.Id
                    where seller.Id==settlement.SellerOrderId select new{order.DeliveredAt,order.DeliveryPostedAt}).SingleOrDefaultAsync(ct);
                var at=e.State==EntityState.Added?delivery?.DeliveryPostedAt??delivery?.DeliveredAt:delivery?.DeliveredAt;
                // An unpaid COD delivery has not earned a seller settlement yet.
                // Only a new settlement may use the immutable collection threshold;
                // existing settlements remain bound to their historical delivery.
                if(e.State==EntityState.Added){
                    var payment=await (from seller in db.Set<SellerOrder>() join p in db.Set<Payment>() on seller.OrderId equals p.OrderId
                        where seller.Id==settlement.SellerOrderId&&p.PaymentMethod=="COD"&&p.PaidAt!=null
                            &&(p.Status=="PAID"||p.Status=="PARTIALLY_REFUNDED"||p.Status=="REFUNDED") select p).SingleOrDefaultAsync(ct);
                    if(payment!=null){
                        var collections=from c in db.Set<CarrierCodCollection>() join s in db.Set<Shipment>() on c.ShipmentId equals s.Id
                            where s.OrderId==payment.OrderId&&s.Carrier=="GHN" select c;
                        var earned=await collections.Where(c=>collections.Where(prior=>prior.CollectedAt<=c.CollectedAt).Sum(prior=>prior.Amount)>=payment.Amount)
                            .MinAsync(c=>(DateTimeOffset?)c.CollectedAt,ct);
                        if(earned>at)at=earned;
                    }
                }
                Check(closed,at);CheckBoth(e,"CreatedAt",closed);
            }
            else if(e.Entity is ShippingCharge charge&&Changed(e,"ActualAmount","ActualConfirmedAt","EstimatedAmount","Payer","Kind","Reference","CreatedAt","ShipmentId","StoreId"))
            {
                if(Changed(e,"Kind","Reference","CreatedAt","ShipmentId","StoreId")||!await db.Set<ShippingChargeEvent>().AnyAsync(x=>x.ShippingChargeId==charge.Id,ct))
                {CheckBoth(e,"ActualConfirmedAt",closed);CheckBoth(e,"CreatedAt",closed);}
            }
        }
    }

    private static bool IsOpenDeliveryPosting(HashSet<DateOnly> closed,DateTimeOffset postedAt,DateTimeOffset deliveredAt)
        => !IsClosed(closed,postedAt)&&postedAt>=deliveredAt&&postedAt>=DateTimeOffset.UtcNow.AddMinutes(-5)&&postedAt<=DateTimeOffset.UtcNow.AddMinutes(5);

    private static async Task<bool> IsFirstLateDeliveryOrderAsync(ApplicationDbContext db,EntityEntry e,HashSet<DateOnly> closed,CancellationToken ct)
    {
        if(e.State!=EntityState.Modified||e.Entity is not Order order||Date(e,"DeliveredAt",true)!=null||Date(e,"DeliveryPostedAt",true)!=null
            ||order.DeliveredAt is not { } deliveredAt||order.DeliveryPostedAt is not { } postedAt||!IsClosed(closed,deliveredAt)
            ||!IsOpenDeliveryPosting(closed,postedAt,deliveredAt)||Changed(e,"PlatformFeeRateSnapshot","ShippingFee","ShippingDiscountAmount")
            ||e.Property("FinanceReviewRequired").IsModified&&!order.FinanceReviewRequired)return false;
        var shipments=db.ChangeTracker.Entries<Shipment>().Where(s=>s.Entity.OrderId==order.Id&&s.State!=EntityState.Deleted
            &&s.Entity.Status!="CANCELLED"&&s.Entity.Status!="cancel").ToArray();
        if(shipments.Length==0||shipments.Any(s=>s.Entity.DeliveredAt==null||s.Entity.Status is not("delivered" or "DELIVERED"))
            ||shipments.Max(s=>s.Entity.DeliveredAt)!=deliveredAt)return false;
        foreach(var shipment in shipments)
            if(shipment.Entity.Carrier=="GHN"&&shipment.Entity.GhnShopId is >0&&shipment.Entity.ProviderUpdatedAt==shipment.Entity.DeliveredAt
                &&await (from ev in db.Set<ShipmentEvent>() join audit in db.Set<AuditLog>() on (Guid?)ev.Id equals audit.EntityId
                    where ev.ShipmentId==shipment.Entity.Id&&ev.Status=="delivered"&&ev.OccurredAt==postedAt&&audit.CreatedAt==postedAt
                        &&audit.EntityType=="ShipmentEvent"&&audit.Action=="LATE_GHN_EVENT_POSTED" select ev.Id).AnyAsync(ct))return true;
        return false;
    }

    private static async Task<bool> IsFirstLateDeliveryShipmentAsync(ApplicationDbContext db,EntityEntry e,HashSet<DateOnly> closed,CancellationToken ct)
    {
        if(e.State!=EntityState.Modified||e.Entity is not Shipment shipment||shipment.Carrier!="GHN"||shipment.GhnShopId is not >0
            ||Date(e,"DeliveredAt",true)!=null||shipment.DeliveredAt is not { } deliveredAt||!IsClosed(closed,deliveredAt)
            ||shipment.ProviderUpdatedAt!=deliveredAt||shipment.Status!="delivered"||Changed(e,"OrderId","Carrier")
            ||shipment.CollectedCodAmount<e.OriginalValues.GetValue<decimal>("CollectedCodAmount"))return false;
        if(e.Property("ShippedAt").IsModified
            &&(Date(e,"ShippedAt",true)!=null||shipment.ShippedAt!=deliveredAt))return false;
        var linkedEvent=db.ChangeTracker.Entries<ShipmentEvent>().FirstOrDefault(ev=>ev.State==EntityState.Added&&ev.Entity.ShipmentId==shipment.Id
            &&ev.Entity.Status=="delivered"&&(ev.Entity.Type is "create" or "switch_status" or "cod")
            &&IsOpenDeliveryPosting(closed,ev.Entity.OccurredAt,deliveredAt)
            &&db.ChangeTracker.Entries<AuditLog>().Any(a=>a.State==EntityState.Added&&a.Entity.Action=="LATE_GHN_EVENT_POSTED"
                &&a.Entity.EntityType=="ShipmentEvent"&&a.Entity.EntityId==ev.Entity.Id&&a.Entity.CreatedAt==ev.Entity.OccurredAt));
        if(linkedEvent==null)return false;
        var payment=await db.Set<Payment>().AsNoTracking().SingleAsync(p=>p.OrderId==shipment.OrderId,ct);
        if(payment.PaymentMethod!="COD")return shipment.CollectedCodAmount==e.OriginalValues.GetValue<decimal>("CollectedCodAmount");
        var persisted=await db.Set<CarrierCodCollection>().Where(c=>c.ShipmentId==shipment.Id).SumAsync(c=>c.Amount,ct);
        var appended=db.ChangeTracker.Entries<CarrierCodCollection>().Where(c=>c.State==EntityState.Added&&c.Entity.ShipmentId==shipment.Id).Sum(c=>c.Entity.Amount);
        return shipment.CollectedCodAmount==payment.Amount&&persisted+appended==shipment.CollectedCodAmount;
    }

    private static async Task<bool> IsJournalBackedCollectionUpdateAsync(ApplicationDbContext db,EntityEntry e,CancellationToken ct)
    {
        if(e.State!=EntityState.Modified||!e.Property("CollectedCodAmount").IsModified
            ||Changed(e,"ShippedAt","DeliveredAt","OrderId","Carrier"))return false;
        var shipment=(Shipment)e.Entity;
        var previous=e.OriginalValues.GetValue<decimal>("CollectedCodAmount");
        if(shipment.Carrier!="GHN"||shipment.CollectedCodAmount<=previous
            ||!await db.Set<Payment>().AnyAsync(p=>p.OrderId==shipment.OrderId&&p.PaymentMethod=="COD",ct))return false;
        var persisted=await db.Set<CarrierCodCollection>().Where(c=>c.ShipmentId==shipment.Id).SumAsync(c=>c.Amount,ct);
        var appended=db.ChangeTracker.Entries<CarrierCodCollection>().Where(c=>c.State==EntityState.Added&&c.Entity.ShipmentId==shipment.Id).Sum(c=>c.Entity.Amount);
        return persisted+appended==shipment.CollectedCodAmount;
    }

    private static bool Changed(EntityEntry e,params string[] fields)=>e.State!=EntityState.Modified||fields.Any(f=>e.Property(f).IsModified);
    private static DateTimeOffset? Date(EntityEntry e,string name,bool old)=> (old?e.OriginalValues[name]:e.CurrentValues[name]) as DateTimeOffset?;
    private static void Check(HashSet<DateOnly> closed,DateTimeOffset? at)
    {
        if(at!=null&&IsClosed(closed,at.Value))throw new FinancePeriodClosedException();
    }
    private static bool IsClosed(HashSet<DateOnly> closed,DateTimeOffset at)
    {var day=DateOnly.FromDateTime(at.ToOffset(TimeSpan.FromHours(7)).Date);return closed.Contains(new DateOnly(day.Year,day.Month,1));}
    private static void CheckBoth(EntityEntry e,string field,HashSet<DateOnly> closed)
    {Check(closed,Date(e,field,false));if(e.State!=EntityState.Added)Check(closed,Date(e,field,true));}
    private static (bool Paid,string Method,decimal Amount,DateTimeOffset? At) PaymentEvent(EntityEntry e,bool old)
    {
        var v=old?e.OriginalValues:e.CurrentValues;var status=(string)v["Status"]!;
        return(status is "PAID" or "PARTIALLY_REFUNDED" or "REFUNDED",(string)v["PaymentMethod"]!,(decimal)v["Amount"]!,v["PaidAt"] as DateTimeOffset?);
    }
    private static void CheckStatusEvent(EntityEntry e,string status,string field,HashSet<DateOnly> closed)
    {
        string[] financial=["Status","Destination",field,"BankConfirmedAt","Amount","ShippingRefundAmount","ShippingDeductionAmount","ActualCashAmount","ReceivedCashAmount","ApprovedAmount","RoundingDifference"];
        if(e.State==EntityState.Modified&&!financial.Where(f=>e.Metadata.FindProperty(f)!=null).Any(f=>e.Property(f).IsModified))return;
        if((string)e.CurrentValues["Status"]! == status)Check(closed,Date(e,field,false));
        if(e.State!=EntityState.Added&&(string)e.OriginalValues["Status"]! == status)Check(closed,Date(e,field,true));
    }

    private static async Task ValidateBaselineAsync(ApplicationDbContext db,ShippingChargeEvent baseline,CancellationToken ct)
    {
        var data=await (from charge in db.Set<ShippingCharge>().AsNoTracking() join shipment in db.Set<Shipment>() on charge.ShipmentId equals shipment.Id
            join order in db.Set<Order>() on shipment.OrderId equals order.Id where charge.Id==baseline.ShippingChargeId
            select new{charge,shipment.ShippedAt,shipment.DeliveredAt,order.ShippingFee,order.ShippingDiscountAmount}).SingleOrDefaultAsync(ct);
        if(data==null)throw new FinancePeriodClosedException();
        var c=data.charge;
        DateTimeOffset? at=c.ActualAmount!=null?c.ActualConfirmedAt??c.CreatedAt:c.Reference.StartsWith("estimate:")?null:c.CreatedAt;
        var amount=at==null?0:c.ActualAmount??c.EstimatedAmount;var contribution=Math.Max(0,data.ShippingFee-data.ShippingDiscountAmount);
        var pass=c.Payer=="PLATFORM"&&c.Kind=="OUTBOUND"&&c.Reference.StartsWith("estimate:");
        var platform=at==null?0:c.Payer=="PLATFORM"?pass?Math.Max(0,amount-contribution):amount:0;
        var customer=at==null?0:pass?Math.Min(amount,contribution):c.Payer=="CUSTOMER"?amount:0;
        if(baseline.Amount!=amount||at!=null&&baseline.OccurredAt!=at||baseline.PlatformCost!=platform||baseline.CustomerLiability!=customer
            ||baseline.ShopLiability!=(c.Payer=="SHOP"?amount:0)||baseline.UnassignedLiability!=(c.Payer=="UNASSIGNED"?amount:0)
            ||baseline.CarrierLiability!=(c.Payer=="CARRIER"?amount:0)||baseline.CustomerRecoveryAmount!=0||baseline.PreviousEventId!=null)throw new FinancePeriodClosedException();
    }

    private static async Task<bool> IsLegacyCollectionCopyAsync(ApplicationDbContext db,CarrierCodCollection copy,CancellationToken ct)
    {
        var shipment=await db.Set<Shipment>().AsNoTracking().SingleOrDefaultAsync(s=>s.Id==copy.ShipmentId,ct);
        if(shipment==null||shipment.Carrier!="GHN"||shipment.CollectedCodAmount<=0||copy.Amount!=shipment.CollectedCodAmount
            ||await db.Set<CarrierCodCollection>().AnyAsync(c=>c.ShipmentId==copy.ShipmentId,ct)
            ||!await db.Set<Payment>().AnyAsync(p=>p.OrderId==shipment.OrderId&&p.PaymentMethod=="COD",ct))return false;
        var original=await db.Set<ShipmentEvent>().Where(e=>e.ShipmentId==shipment.Id&&(e.Status=="delivered"||e.Status=="DELIVERED")
            &&(e.Type=="create"||e.Type=="switch_status"||e.Type=="cod")).MinAsync(e=>(DateTimeOffset?)e.OccurredAt,ct);
        return original==copy.CollectedAt&&db.ChangeTracker.Entries<CarrierCodCollection>()
            .Count(e=>e.State==EntityState.Added&&e.Entity.ShipmentId==copy.ShipmentId&&e.Entity.Amount==copy.Amount&&e.Entity.CollectedAt==copy.CollectedAt)==1;
    }
}
