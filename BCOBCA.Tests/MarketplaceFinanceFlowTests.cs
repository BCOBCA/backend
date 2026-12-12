using System.Net;
using System.Text;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData("COD",3,false)]
    [InlineData("COD",8,true)]
    [InlineData("ONLINE",3,false)]
    [InlineData("ONLINE",8,true)]
    public async Task ProtectionControlsCreditIndependentlyOfPlatformReceipt(string method,int days,bool mature)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("PROTECTION-RECEIPT-GATES",days,method);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            db.ChangeTracker.Clear();Assert.True(await f.Ledger.CompleteLegacyDeliveryOneAsync(default));db.ChangeTracker.Clear();Assert.Equal(mature,await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            Assert.False(await f.Ledger.SettleOneAsync(default));var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(mature?95000:0,wallet.Summary.AvailableBalance);Assert.Equal(0,wallet.Summary.DebtBalance);
            Assert.Equal(mature?1:0,await db.Set<ShopLedgerEntry>().CountAsync(l=>l.Type=="SETTLEMENT_CREDIT"));Assert.Equal("COMPLETED",(await db.Orders.AsNoTracking().SingleAsync()).Status);
        });
    }
    private sealed class Fixture(ApplicationDbContext db)
    {
        public readonly IConfiguration Config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["Security:BankDataKey"] = Convert.ToBase64String(new byte[32]),["Membership:SpendPerPoint"] = "10000",["Shipping:Ghn:TestToken"] = "fixture-token",["Affiliate:ApprovalHoldDays"] = "0" }).Build();
        public Account Admin = new() { Email = "finance-admin@example.test",Role = "Admin",Status = 1 };
        public Account Owner = new() { Email = "finance-owner@example.test",Status = 1 };
        public Account BuyerAccount = new() { Email = "finance-buyer@example.test",Status = 1 };
        public User Buyer = null!;public Store Shop = null!;public Brand Brand = null!;public Product Product = null!;public ProductVariant Variant = null!;
        public CommerceStore Repo => new(db);
        public FinanceService Finance => new(Repo,Config);
        public MarketplaceLedgerService Ledger => new(Repo,Config,Finance);
        public AfterSalesService Cases => new(Repo,Ledger);
        public async Task FundSponsorshipsAsync()
        {
            await using var tx = await Repo.BeginTransactionAsync(default);
            foreach (var program in await db.Set<AffiliateSponsorship>().Where(p =>
                !db.Set<PlatformWalletReserve>().Any(r => r.Kind == "AFFILIATE" && r.SourceId == p.Id && r.IsFunded)).ToArrayAsync())
            {
                await new PlatformWalletService(Repo).FundAffiliateAsync(Admin.Id, program, default);
                await Repo.SaveChangesAsync(default);
            }
            await tx.CommitAsync(default);
        }

        public async Task ReturnDeliveredAsync(Guid refundId, string trackingCode)
        {
            var refund = await db.Refunds.SingleAsync(r => r.Id == refundId);
            db.Add(new ReturnShipment { RefundId = refundId, StoreId = Shop.Id, RequestedByAccountId = Owner.Id,
                ClientReference = "test-return-" + refundId.ToString("N"), Carrier = "GHN",
                GhnShopId = 123, TrackingCode = trackingCode, Status = "DELIVERED",
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-1), DeliveredAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }

        private string? returnProof;
        public string ReturnProof()
        {
            if (returnProof != null) return returnProof;
            var id = Guid.NewGuid();
            returnProof = $"https://res.cloudinary.com/fixture/image/upload/buyer-return-{id:N}.jpg";
            db.Add(new AfterSalesAttachment { Id = id, UploaderAccountId = BuyerAccount.Id, Url = returnProof,
                MediaType = "image/jpeg", FileName = "buyer-return.jpg", SizeBytes = 1024, CreatedAt = DateTimeOffset.UtcNow });
            db.SaveChanges();
            return returnProof;
        }

        public RefundSettlementService Refunds => new(Repo);
        // These regression cases explicitly exercise historical bank/provider refunds.
        public async Task SetOriginalRefundStatusAsync(Guid actor, Guid id, RefundStatusRequest input, CancellationToken ct)
        {
            var refund = await db.Set<Refund>().SingleAsync(r => r.Id == id, ct);
            refund.Destination = "ORIGINAL";
            await db.SaveChangesAsync(ct);
            await Refunds.SetRefundStatusAsync(actor, id, input, ct);
        }

        public SellerWalletService Wallet => new(Repo);
        public AdminFinanceService Reports => new(Repo,Ledger);
        public async Task Initialize(decimal platformCapital = 0)
        {
            Buyer = new User { AccountId = BuyerAccount.Id,FullName = "Khách kiểm thử",ReferralCode = "FINANCE7" };
            Shop = new Store { OwnerAccountId = Owner.Id,Name = "Shop tài chính",Slug = "finance-shop",StoreType = 1,Status = 1 };
            Brand = new Brand { OwnerAccountId = Owner.Id,Name = "Brand",Slug = "finance-brand",Status = 1 };
            var category = new Category { Name = "Finance",Slug = "finance",IsActive = true };
            Product = new Product { BrandId = Brand.Id,StoreId = Shop.Id,CategoryId = category.Id,Name = "Sản phẩm",Slug = "finance-product",SKU = "FINANCE",BasePrice = 100000,Status = 1 };
            Variant = new ProductVariant { ProductId = Product.Id,SKU = "FINANCE-V",VariantName = "Mẫu A",Price = 100000,StockQuantity = 20,IsActive = true };
            db.AddRange(Admin,Owner,BuyerAccount,Buyer,Shop,Brand,category,Product,Variant,new UserMembership { UserId = Buyer.Id,TierId = await db.Set<MembershipTier>().Select(t => t.Id).FirstAsync(),MemberCode = "FINANCE-MEMBER" });
            if (platformCapital > 0) db.Add(new PlatformWalletEntry { ActorAccountId = Admin.Id, Type = "TOPUP", Reference = "fixture-capital", Description = "Vốn kiểm thử phát hành voucher thưởng", CashDelta = platformCapital });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
        }
        public async Task<(Order Order,Payment Payment,Shipment Shipment,SellerSettlement? Settlement,OrderItem Item)> Add(string code,int days = 8,string method = "COD",bool paid = true,bool earnings = true,int quantity = 1)
        {
            var delivered = DateTimeOffset.UtcNow.AddDays(-days);
            var order = new Order { UserId = Buyer.Id,OrderCode = code,Status = "DELIVERED",PaymentStatus = paid ? "PAID" : "UNPAID",Subtotal = 100000,TotalAmount = 100000,IdempotencyKey = code,CreatedAt = delivered.AddDays(-1),DeliveredAt = delivered,ProtectionExpiresAt = delivered.AddDays(7),PlatformFeeRateSnapshot = .05m };
            var payment = new Payment { OrderId = order.Id,PaymentMethod = method,Amount = 100000,Currency = "VND",Status = paid ? "PAID" : "PENDING",PaidAt = paid ? delivered : null,CreatedAt = order.CreatedAt };
            var shipment = new Shipment { OrderId = order.Id,Carrier = "GHN",GhnShopId = 123,TrackingCode = code,Status = "delivered",DeliveredAt = delivered,CollectedCodAmount = paid && method == "COD" ? 100000 : 0 };
            var seller = new SellerOrder { OrderId = order.Id,StoreId = Shop.Id,BrandId = Brand.Id,Status = "DELIVERED",Subtotal = 100000,TotalAmount = 100000,CreatedAt = delivered };
            var item = new OrderItem { OrderId = order.Id,StoreId = Shop.Id,BrandId = Brand.Id,ProductId = Product.Id,VariantId = Variant.Id,ProductName = "Sản phẩm",SKU = code,Quantity = quantity,UnitPrice = 100000m/quantity,TotalPrice = 100000 };
            SellerSettlement? settlement = earnings ? new() { SellerOrderId = seller.Id,StoreId = Shop.Id,BrandId = Brand.Id,GrossAmount = 100000,FeeAmount = 5000,NetAmount = 95000,Status = "PENDING",CreatedAt = delivered } : null;
            db.AddRange(order,payment,shipment,seller,item);if (settlement != null) db.Add(settlement);
            db.Add(new AuditLog{AccountId=BuyerAccount.Id,EntityType="Order",EntityId=order.Id,Action="ORIGINAL_FUNDING_CAPTURED",CreatedAt=order.CreatedAt});
            if(paid&&method=="COD")db.Add(new ShipmentEvent{ShipmentId=shipment.Id,Type="switch_status",Status="delivered",OccurredAt=delivered});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();return (order,payment,shipment,settlement,item);
        }
        public Task<Guid> Match(Shipment shipment,decimal amount,string reference,decimal cash,Guid[]? charges = null)
            => Ledger.ReconcileAsync(Admin.Id,new(reference,reference+"-bank",DateTimeOffset.UtcNow,cash,[new(shipment.Id,amount)],charges ?? [],"Đối chiếu chứng từ chuyển tiền thực tế"),default);
        public async Task<Guid> RecordShopChargeAsync(BCOBCA.BLL.DTOs.ShippingChargeInput input)
        {
            var id=await Ledger.RecordChargeAsync(Admin.Id,input with{Payer="UNASSIGNED"},default);db.ChangeTracker.Clear();
            if(!await db.Set<OrderComplaint>().AnyAsync(c=>c.Id==id)){
                var orderId=await db.Shipments.Where(s=>s.Id==input.ShipmentId).Select(s=>s.OrderId).SingleAsync();
                db.Add(new OrderComplaint{Id=id,OrderId=orderId,UserId=Buyer.Id,Subject="Verified shop-fault test case",Status="RESOLVED",Resolution=input.Reason,ResolvedAt=DateTimeOffset.UtcNow});
                await db.SaveChangesAsync();db.ChangeTracker.Clear();
            }
            await Ledger.DecideShippingLiabilityAsync(Admin.Id,id,new(id,"SHOP_FAULT",input.Reference,input.Reason,"COMPLAINT",id),default);db.ChangeTracker.Clear();return id;
        }
    }
    [Fact]
    public async Task CodCreditsOnceBeforeRemittanceAndWithdrawalReservesAvailableBalance()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();var order = await f.Add("COD-ROUNDTRIP");
            Assert.True(await f.Ledger.SettleOneAsync(default));
            var waiting = await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);
            Assert.Equal(95000,waiting.Summary.AvailableBalance);Assert.Equal(0,waiting.Summary.WaitingFundsBalance);
            var charge = await f.Ledger.RecordChargeAsync(f.Admin.Id,new(order.Shipment.Id,"OUTBOUND","PLATFORM",30000,30000,"GHN-FEE-1","Phí giao hàng do sàn tài trợ"),default);
            await f.Match(order.Shipment,50000,"GHN-PART-1",50000);
            Assert.False(await f.Ledger.SettleOneAsync(default));
            await f.Match(order.Shipment,50000,"GHN-PART-2",50000);
            Assert.False(await f.Ledger.SettleOneAsync(default));
            Assert.Equal(1,await db.Set<ShopLedgerEntry>().CountAsync(l => l.Type == "SETTLEMENT_CREDIT"));
            var wallet = await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(95000,wallet.Summary.AvailableBalance);
            Assert.Equal("COMPLETED",await db.Orders.Where(o => o.Id == order.Order.Id).Select(o => o.Status).SingleAsync());
            var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var period = new FinancePeriod(today.AddDays(-29),today);
            var overview = await f.Reports.OverviewAsync(f.Admin.Id,period,default);
            Assert.Equal(100000,overview.Period["customerPaid"]);Assert.Equal(100000,overview.Period["codCashReceived"]);Assert.Equal(0,overview.Period["carrierFeesOffset"]);Assert.Equal(30000,overview.Balances["carrierPayable"]);
            Assert.Equal(0,overview.Period["carrierCashPaid"]);Assert.Equal(5000,overview.Period["platformFee"]);Assert.Equal(0,overview.Balances["codReceivable"]);
            foreach (var section in new[] { "TRANSACTIONS","STORES","SETTLEMENTS","CARRIER","CHARGES","WITHDRAWALS","REFUNDS","DEBTS","PAYMENTS","SHIPMENTS","COMPLAINTS" })
                _ = await f.Reports.RecordsAsync(f.Admin.Id,section,period,default);
            var settings = await f.Ledger.SettingsAsync(default);
            var input = new ShopWithdrawalInput(90000,"Ngân hàng kiểm thử","123456789012","NGUOI NHAN",settings.Revision);
            var id = await f.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,"withdraw-1",input,default);
            Assert.Equal(id,await f.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,"withdraw-1",input,default));
            Assert.DoesNotContain("123456789012",(await db.Set<ShopWithdrawal>().SingleAsync()).DetailsEncrypted);
            wallet = await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(5000,wallet.Summary.AvailableBalance);Assert.Equal(90000,wallet.Summary.ReservedBalance);
            await Assert.ThrowsAsync<BusinessException>(() => f.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,"withdraw-2",input,default));
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,id,new("APPROVED","Đã kiểm tra thông tin thụ hưởng"),default);
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,id,new("PAID","Đã đối chiếu chuyển khoản thực tế","BANK-PAID-1"),default);
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,id,new("PAID","Đã đối chiếu chuyển khoản thực tế","BANK-PAID-1"),default);
            Assert.Equal(1,await db.Set<ShopLedgerEntry>().CountAsync(l => l.Type == "WITHDRAW_PAID"));
            await f.RecordShopChargeAsync(new(order.Shipment.Id,"CUSTOMER_RETURN","SHOP",20000,20000,"SHOP-RETURN-FEE","Kết luận shop chịu phí trả hàng"));
            // Finalized shop fault includes both the actual outbound 30000 and
            // actual return 20000; only the remaining wallet 5000 is recoverable now.
            wallet = await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(0,wallet.Summary.AvailableBalance);Assert.Equal(45000,wallet.Summary.DebtBalance);
            var next = await f.Add("COD-DEBT-RECOVERY");await f.Match(next.Shipment,100000,"GHN-RECOVERY",100000);
            Assert.True(await f.Ledger.SettleOneAsync(default));
            wallet = await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(50000,wallet.Summary.AvailableBalance);Assert.Equal(0,wallet.Summary.DebtBalance);
            Assert.Equal(45000,await db.Set<ShopLedgerEntry>().Where(l => l.Type == "DEBT_OFFSET").SumAsync(l => l.OffsetAmount));
            await Assert.ThrowsAsync<BusinessException>(() => f.Reports.OverviewAsync(f.Owner.Id,period,default));
        });
    }
    [Fact]
    public async Task PartialReturnsUseOriginalMoneyAndHoldUntilActualRefundEvenPastDaySeven()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();var order = await f.Add("PARTIAL-RETURN",6,quantity: 3);
            var input = new ReturnCaseInput("Giao sai một sản phẩm","RETURN_REFUND",[new(order.Item.Id,1)],[f.ReturnProof()]);
            var id = await f.Cases.RequestAsync(f.Buyer.Id,order.Order.Id,"return-one",input,default);
            Assert.Equal(id,await f.Cases.RequestAsync(f.Buyer.Id,order.Order.Id,"return-one",input,default));
            var detail = await f.Cases.DetailAsync(f.Owner.Id,id,f.Shop.Id,false,default);
            Assert.Equal(33333.33m,detail.Amount);Assert.Equal(24,(detail.ResponseDueAt!.Value-detail.CreatedAt).TotalHours,6);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Chấp nhận trả sản phẩm giao sai",[]),default);
            await f.ReturnDeliveredAsync(id, "RETURN-TRACK");
            await f.Cases.ShipmentAsync(f.Buyer.Id,id,new("GHN","RETURN-TRACK","Đã bàn giao vận chuyển trả hàng"),default);
            await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,id,new("RECEIVED","Đã nhận hàng trả từ vận chuyển"),default);
            Assert.Equal("PENDING",await db.Refunds.Where(r => r.Id == id).Select(r => r.Status).SingleAsync());
            await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Kiểm tra xác nhận hàng trả đúng"),default);
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id,id,new("APPROVED","",true,"Admin lưu quyết định nhập lại kho trước khi thực hiện hoàn"),default);
            var tracked = await db.Orders.SingleAsync(o => o.Id == order.Order.Id);tracked.DeliveredAt = DateTimeOffset.UtcNow.AddDays(-8);tracked.ProtectionExpiresAt = tracked.DeliveredAt.Value.AddDays(7);
            (await db.Shipments.SingleAsync(s => s.Id == order.Shipment.Id)).DeliveredAt = tracked.DeliveredAt;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Match(order.Shipment,100000,"RETURN-COD-RECEIPT",100000);
            Assert.False(await f.Ledger.SettleOneAsync(default));
            await Assert.ThrowsAsync<BusinessException>(()=>f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","",true,"Thiếu chứng từ hoàn tiền thực tế"),default));db.ChangeTracker.Clear();
            Assert.Equal("APPROVED",(await db.Refunds.AsNoTracking().SingleAsync(r=>r.Id==id)).Status);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","BANK-PARTIAL-REFUND",true,"Đã xác nhận chuyển tiền khách thực tế"),default);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","BANK-PARTIAL-REFUND",true,"Đã xác nhận chuyển tiền khách thực tế"),default);
            var payment = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == order.Payment.Id);Assert.Equal("PARTIALLY_REFUNDED",payment.Status);
            var settlement = await db.SellerSettlements.AsNoTracking().SingleAsync();Assert.Equal(33333.33m,settlement.RefundedGross);Assert.Equal(1666.67m,settlement.RefundedFee);Assert.Equal(31666.66m,settlement.RefundedNet);
            Assert.True(await f.Ledger.SettleOneAsync(default));
            Assert.Equal(63333.34m,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.AvailableBalance);
            Assert.Equal(21,(await db.ProductVariants.SingleAsync()).StockQuantity);
            await Assert.ThrowsAsync<BusinessException>(() => f.Cases.RequestAsync(f.Buyer.Id,order.Order.Id,"too-late",input,default));
            Assert.Equal(id,await f.Cases.RequestAsync(f.Buyer.Id,order.Order.Id,"return-one",input,default));
        });
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShopTimeoutAndComplaintNeverReleaseDisputedFunds(bool shopRejects)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();var order = await f.Add("TIMEOUT-RETURN",3);
            var id = await f.Cases.RequestAsync(f.Buyer.Id,order.Order.Id,"timeout",new("Sản phẩm không đúng mô tả","REFUND_ONLY",[],[f.ReturnProof()]),default);
            if(shopRejects){await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("REJECT","Shop không đồng ý, cần admin xác minh",[]),default);db.ChangeTracker.Clear();}
            else{var r = await db.Refunds.SingleAsync(x => x.Id == id);r.StageDueAt = r.ShopResponseDueAt = DateTimeOffset.UtcNow.AddMinutes(-1);await db.SaveChangesAsync();db.ChangeTracker.Clear();Assert.True(await f.Cases.EscalateOneAsync(default));Assert.False(await f.Cases.EscalateOneAsync(default));}
            Assert.Equal("ESCALATED",(await f.Cases.DetailAsync(f.Admin.Id,id,null,true,default)).ReturnStage);
            var c = await f.Cases.ComplainAsync(f.Buyer.Id,order.Order.Id,new(id,"Yêu cầu admin giải quyết",[]),default);
            var o = await db.Orders.SingleAsync(x => x.Id == order.Order.Id);o.DeliveredAt = DateTimeOffset.UtcNow.AddDays(-8);o.ProtectionExpiresAt = o.DeliveredAt.Value.AddDays(7);
            (await db.Shipments.SingleAsync(s => s.Id == order.Shipment.Id)).DeliveredAt = o.DeliveredAt;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Match(order.Shipment,100000,"TIMEOUT-RECEIPT",100000);
            Assert.False(await f.Ledger.SettleOneAsync(default));
            await f.Cases.AdminDecisionAsync(f.Admin.Id,id,new("REJECT","Kết quả xác minh không chấp nhận",[]),default);
            db.ChangeTracker.Clear();
            var complaint = await db.Set<OrderComplaint>().AsNoTracking().SingleAsync(x => x.Id == c);
            Assert.Equal("RESOLVED", complaint.Status);Assert.NotNull(complaint.ResolvedAt);
            await Assert.ThrowsAsync<BusinessException>(() => f.Cases.ResolveComplaintAsync(f.Admin.Id,c,new("REJECTED","Kh?ng x? l? l?i khi?u n?i ?? c? k?t qu?"),default));
            Assert.True(await f.Ledger.SettleOneAsync(default));
        });
    }
    [Theory]
    [InlineData("REJECTED")]
    [InlineData("FAILED")]
    public async Task ConcurrentWorkersAndWithdrawalRequestsCannotDoubleCreditOrOverspend(string outcome)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();var order = await f.Add("CONCURRENT");await f.Match(order.Shipment,100000,"CONCURRENT-RECEIPT",100000);
            async Task RunWorker()
            {
                await using var other = new ApplicationDbContext(options);var separate = new Fixture(other);
                try { await separate.Ledger.SettleOneAsync(default); } catch (Exception e) when (DatabaseConflicts.IsConcurrency(e)) { }
            }
            await Task.WhenAll(RunWorker(),RunWorker());
            Assert.Equal(1,await db.Set<ShopLedgerEntry>().CountAsync(l => l.Type == "SETTLEMENT_CREDIT"));
            var settings = await f.Ledger.SettingsAsync(default);
            async Task Reserve(string key)
            {
                await using var other = new ApplicationDbContext(options);var separate = new Fixture(other);
                try { await separate.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,key,new(50000,"Test bank","1234567890","TEST RECEIVER",settings.Revision),default); }
                catch (BusinessException e) when (e.StatusCode == 409) { }
                catch (Exception e) when (DatabaseConflicts.IsConcurrency(e)) { }
            }
            await Task.WhenAll(Reserve("concurrent-a"),Reserve("concurrent-b"));
            Assert.Equal(1,await db.Set<ShopWithdrawal>().CountAsync());
            var id = await db.Set<ShopWithdrawal>().Select(w => w.Id).SingleAsync();
            if(outcome=="FAILED"){await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,id,new("APPROVED","Đã kiểm tra thông tin thụ hưởng"),default);db.ChangeTracker.Clear();}
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,id,new(outcome,"Thông tin thụ hưởng cần xác minh lại"),default);
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,id,new(outcome,"Thông tin thụ hưởng cần xác minh lại"),default);
            Assert.Equal(95000,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.AvailableBalance);
            Assert.Equal(1,await db.Set<ShopLedgerEntry>().CountAsync(l => l.Type == "WITHDRAW_RELEASE"));
        });
    }
}
