using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CorrectingLegacyShopLiabilityNeverInventsARefundWithoutAnOriginalWalletDebit(bool changePayer)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("LEGACY-SHOP-NO-DEBIT",0);
            var fee=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Kind="SURCHARGE",Payer="SHOP",Reference="LEGACY-NO-DEBIT-PROOF",ActualAmount=100,ActualConfirmedAt=DateTimeOffset.UtcNow};
            var complaint=new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Subject="Final platform fault decision",Status="RESOLVED",Resolution="Platform responsible",ResolvedAt=DateTimeOffset.UtcNow};
            db.AddRange(fee,complaint);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            if(changePayer)await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,fee.Id,new(Guid.NewGuid(),"PLATFORM_FAULT","FINAL-CASE-EVIDENCE","No proof that the legacy shop allocation ever debited its wallet","COMPLAINT",complaint.Id),default);
            else await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,fee.Id,new(Guid.NewGuid(),0,DateTimeOffset.UtcNow,"VOIDED-LEGACY-INVOICE","VERIFIED-GHN-WAIVER","No fabricated shop credit from unverified historical liability"),default);
            db.ChangeTracker.Clear();var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);
            Assert.Equal(0,wallet.Summary.AvailableBalance);Assert.Equal(0,wallet.Summary.DebtBalance);
            Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Amount!=0).ToArrayAsync());
            Assert.Single(await db.Set<AuditLog>().Where(a=>a.Action=="LEGACY_SHIPPING_DEBIT_EVIDENCE_REVIEW").ToArrayAsync());
        });
    }

    [Fact]
    public async Task MultipleSellerRowsOfOneShopRecoverTheSameShippingDebtOnlyOnce()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MULTI-SELLER-SHIPPING-DEBT",8);
            var first=await db.SellerOrders.SingleAsync();first.Subtotal=50000;first.TotalAmount=50000;
            var original=await db.SellerSettlements.SingleAsync();original.GrossAmount=50000;original.FeeAmount=2500;original.NetAmount=47500;
            var line=await db.OrderItems.SingleAsync();line.UnitPrice=50000;line.TotalPrice=50000;
            var brand=new Brand{OwnerAccountId=f.Owner.Id,Name="Second brand",Slug="second-brand",Status=1};
            var product=new Product{BrandId=brand.Id,StoreId=f.Shop.Id,CategoryId=f.Product.CategoryId,Name="Second product",Slug="second-product",SKU="SECOND",BasePrice=50000,Status=1};
            var variant=new ProductVariant{ProductId=product.Id,SKU="SECOND-V",VariantName="Second",Price=50000,StockQuantity=20,IsActive=true};
            var second=new SellerOrder{OrderId=data.Order.Id,StoreId=f.Shop.Id,BrandId=brand.Id,Status="DELIVERED",Subtotal=50000,TotalAmount=50000};
            db.AddRange(brand,product,variant,second,new OrderItem{OrderId=data.Order.Id,StoreId=f.Shop.Id,BrandId=brand.Id,ProductId=product.Id,VariantId=variant.Id,ProductName="Second",SKU="SECOND-V",Quantity=1,UnitPrice=50000,TotalPrice=50000},
                new SellerSettlement{SellerOrderId=second.Id,StoreId=f.Shop.Id,BrandId=brand.Id,GrossAmount=50000,FeeAmount=2500,NetAmount=47500,Status="PENDING"});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var fee=await f.RecordShopChargeAsync(new(data.Shipment.Id,"SURCHARGE","SHOP",50000,50000,"MULTI-ROW-ACTUAL-FEE","Final shop fault and actual carrier fee"));
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            Assert.Equal(50000,await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="DEBT_OFFSET").SumAsync(e=>e.OffsetAmount));
            Assert.Equal(50000,await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_RECOVERY").SumAsync(e=>e.OffsetAmount));
            Assert.Equal(45000,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.AvailableBalance);
            var detail=await f.Ledger.ShippingDetailAsync(f.Admin.Id,fee,default);Assert.Equal(50000,detail.ShopRecovered);Assert.Equal(0,detail.ShopDebt);
        });
    }

    [Theory]
    [InlineData("COD","SHOP_FAULT")]
    [InlineData("MOMO","SHOP_FAULT")]
    [InlineData("COD","PLATFORM_FAULT")]
    [InlineData("MOMO","PLATFORM_FAULT")]
    public async Task FaultRefundsFullOriginalShippingOnceEvenForPartialGoodsWithoutChargingAnUnconfirmedQuote(string method,string cause)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("FULL-SHIPPING-PARTIAL-GOODS",3,method,earnings:false,quantity:2);
            var order=await db.Orders.SingleAsync();order.ShippingFee=30000;order.TotalAmount=130000;
            (await db.Payments.SingleAsync()).Amount=130000;(await db.Shipments.SingleAsync()).CollectedCodAmount=method=="COD"?130000:0;
            var quote=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Kind="OUTBOUND",Payer="PLATFORM",Reference="estimate:"+data.Shipment.Id,EstimatedAmount=30000};
            db.AddRange(quote,new AuditLog{EntityType="ShippingCharge",EntityId=quote.Id,Action="SHIPPING_QUOTE_CAPTURED",CreatedAt=DateTimeOffset.UtcNow});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();}db.ChangeTracker.Clear();
            async Task<Guid> ReturnOne(string key){
                var id=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,key,new("Finalized fault with an eligible return","RETURN_REFUND",[new(data.Item.Id,1)],[f.ReturnProof()]),default);db.ChangeTracker.Clear();
                await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Accept the return",[]),default);db.ChangeTracker.Clear();
                await f.ReturnDeliveredAsync(id, "RETURN-"+key);
                await f.Cases.ShipmentAsync(f.Buyer.Id,id,new("GHN","RETURN-"+key,"Actual return transport"),default);db.ChangeTracker.Clear();
                await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,id,new("RECEIVED","Returned goods received"),default);db.ChangeTracker.Clear();
                await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Inspection accepts returned goods"),default);db.ChangeTracker.Clear();return id;
            }
            var first=await ReturnOne("first-item");
            var decision=new ShippingLiabilityInput(Guid.NewGuid(),cause,"FINAL-FAULT-PROOF","Final fault decision and full original shipping reimbursement","REFUND",first);
            await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,quote.Id,decision,default);db.ChangeTracker.Clear();
            await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,quote.Id,decision,default);db.ChangeTracker.Clear();
            var refund=await db.Refunds.SingleAsync();Assert.Equal(80000,refund.Amount);Assert.Equal(30000,refund.ShippingRefundAmount);
            var pendingDay=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"SHIPPING_QUOTES",new(pendingDay,pendingDay),default)).Items);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CHARGES",new(pendingDay,pendingDay),default)).Items);
            Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_DEBIT").ToArrayAsync());
            var invoiceAt=DateTimeOffset.UtcNow;
            await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,quote.Id,new(Guid.NewGuid(),28000,invoiceAt,"ACTUAL-GHN-INVOICE","ACTUAL-RETURN-CARRIER-PROOF","Confirmed carrier obligation after the quote"),default);db.ChangeTracker.Clear();
            var invoiceDebt=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",new(pendingDay,pendingDay),default)).Items);
            Assert.True(Math.Abs((invoiceDebt.CreatedAt-invoiceAt).TotalMilliseconds)<1);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,first,new("COMPLETED","REFUND-FIRST-GOODS-AND-FULL-SHIP",false,"Verified customer reimbursement",DateTimeOffset.UtcNow,80000),default);db.ChangeTracker.Clear();
            Assert.Equal(50000,(await db.Set<UserMembership>().SingleAsync()).TotalQualifiedSpend);Assert.Equal(5,(await db.Refunds.SingleAsync()).ReversedPoints);
            Assert.Equal(2500,(await db.SellerSettlements.SingleAsync()).RefundedFee);
            var second=await ReturnOne("second-item");
            await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,quote.Id,decision with{CommandId=Guid.NewGuid(),CaseId=second},default);db.ChangeTracker.Clear();
            var next=await db.Refunds.SingleAsync(r=>r.Id==second);Assert.Equal(50000,next.Amount);Assert.Equal(0,next.ShippingRefundAmount);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,second,new("COMPLETED","REFUND-SECOND-GOODS",false,"Verified remaining merchandise reimbursement",DateTimeOffset.UtcNow,50000),default);db.ChangeTracker.Clear();
            Assert.Equal(30000,await db.Refunds.SumAsync(r=>r.ShippingRefundAmount));Assert.Equal(130000,await db.Refunds.SumAsync(r=>r.ActualCashAmount));
            Assert.Equal(0,(await db.Set<UserMembership>().SingleAsync()).TotalQualifiedSpend);Assert.Equal(10,await db.Refunds.SumAsync(r=>r.ReversedPoints));
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var summary=await f.Reports.OverviewAsync(f.Admin.Id,new(today.AddDays(-5),today),default);
            Assert.Equal(0,summary.Period["platformFee"]);Assert.Equal(130000,summary.Period["refundPaid"]);
            Assert.Equal(cause=="SHOP_FAULT"?28000:0,summary.Period["shopShippingCost"]);Assert.Equal(cause=="PLATFORM_FAULT"?28000:0,summary.Period["platformShippingCost"]);
            Assert.Equal(cause=="SHOP_FAULT"?28000:0,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.DebtBalance);
        });
    }

    [Theory]
    [InlineData("COD",1)]
    [InlineData("COD",2)]
    [InlineData("MOMO",1)]
    [InlineData("MOMO",2)]
    public async Task PublishedCustomerReturnFeeReducesActualRefundOnceWithoutChangingOriginalMerchandiseReversals(string method,int returnedQuantity)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("DISCLOSED-CUSTOMER-RETURN",3,method,quantity:2);
            var refundId=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"change-of-mind",new("Valid change of mind under published return policy","RETURN_REFUND",[new(data.Item.Id,returnedQuantity)],[f.ReturnProof()]),default);db.ChangeTracker.Clear();
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,refundId,new("ACCEPT","Accept eligible customer return",[]),default);db.ChangeTracker.Clear();
            await f.ReturnDeliveredAsync(refundId, "ACTUAL-RETURN-SERVICE");
            await f.Cases.ShipmentAsync(f.Buyer.Id,refundId,new("GHN","ACTUAL-RETURN-SERVICE","Customer handed over the returned goods"),default);db.ChangeTracker.Clear();
            await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,refundId,new("RECEIVED","Actual returned goods received"),default);db.ChangeTracker.Clear();
            await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,refundId,new("ACCEPT","Inspection accepts the returned goods"),default);db.ChangeTracker.Clear();
            var fee=await f.Ledger.RecordChargeAsync(f.Admin.Id,new(data.Shipment.Id,"CUSTOMER_RETURN","UNASSIGNED",20000,20000,"ACTUAL-CUSTOMER-RETURN-INVOICE","Verified actual return invoice"),default);db.ChangeTracker.Clear();
            var policy=new CustomerReturnPolicyEvidence("RETURN-POLICY-V1","PUBLISHED-RETURN-POLICY",data.Order.CreatedAt.AddDays(-1),"CUSTOMER-DISCLOSURE",data.Order.CreatedAt.AddHours(-1));
            var decision=new ShippingLiabilityInput(Guid.NewGuid(),"CUSTOMER_CHANGE_AFTER_DELIVERY","RETURN-POLICY-EVIDENCE","Published policy and advance disclosure verified","REFUND",refundId,policy);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,fee,decision with{CustomerPolicy=policy with{PublishedAt=DateTimeOffset.UtcNow}},default));db.ChangeTracker.Clear();
            await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,fee,decision,default);db.ChangeTracker.Clear();
            var deduction=new ShippingDeductionInput(Guid.NewGuid(),refundId,20000,"CUSTOMER-RETURN-FEE-NOTICE","Disclosed actual fee withheld only from this approved refund");
            await f.Ledger.DeductCustomerReturnFeeAsync(f.Admin.Id,fee,deduction,default);db.ChangeTracker.Clear();
            await f.Ledger.DeductCustomerReturnFeeAsync(f.Admin.Id,fee,deduction,default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.DeductCustomerReturnFeeAsync(f.Admin.Id,fee,deduction with{CommandId=Guid.NewGuid(),Amount=1},default));db.ChangeTracker.Clear();
            var refund=await db.Refunds.SingleAsync();var gross=50000*returnedQuantity;var payable=gross-20000;
            Assert.Equal(gross,refund.Amount);Assert.Equal(20000,refund.ShippingDeductionAmount);Assert.Null(refund.ActualCashAmount);
            var detail=await f.Cases.DetailAsync(f.BuyerAccount.Id,refundId,null,false,default);Assert.Equal(payable,detail.CustomerRefundAmount);Assert.Equal(20000,detail.ShippingDeductionAmount);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,refundId,new("COMPLETED","ACTUAL-REFUND-AFTER-RETURN-FEE",false,"Verified actual net customer refund",DateTimeOffset.UtcNow,payable),default);db.ChangeTracker.Clear();
            refund=await db.Refunds.SingleAsync();Assert.Equal(payable,refund.ActualCashAmount);Assert.Equal(0,refund.RoundingDifference);
            var settlement=await db.SellerSettlements.SingleAsync();Assert.Equal(gross,settlement.RefundedGross);Assert.Equal(gross*.05m,settlement.RefundedFee);Assert.Equal(gross*.95m,settlement.RefundedNet);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(today.AddDays(-6),today),default);
            Assert.Equal(100000,overview.Period["customerPaid"]);Assert.Equal(payable,overview.Period["refundPaid"]);Assert.Equal(20000,overview.Period["returnShippingDeducted"]);
            Assert.Equal(gross,overview.Period["refundGrossEntitlement"]);Assert.Equal(20000,overview.Period["customerShippingCost"]);Assert.Equal(0,overview.Period["platformShippingCost"]);
            Assert.Equal(5000-gross*.05m,overview.Period["platformFee"]);Assert.Equal(method=="COD"?payable:0,overview.Period["refundCashPaid"]);
            Assert.Equal(3,await db.Set<ShippingChargeEvent>().CountAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_DEBIT").ToArrayAsync());
        });
    }

    [Theory]
    [InlineData("COD")]
    [InlineData("MOMO")]
    public async Task VerifiedShopFaultCreatesOneDebtAndFutureSettlementRecoversItWithoutReducingFeeRevenue(string method)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("SHOP-FAULT-RECOVERY",method:method);
            var input=new ShippingChargeInput(data.Shipment.Id,"CUSTOMER_RETURN","SHOP",50000,50000,"VERIFIED-SHOP-FAULT-INVOICE","Finalized wrong-product complaint and actual carrier return invoice");
            var id=await f.RecordShopChargeAsync(input);Assert.Equal(id,await f.RecordShopChargeAsync(input));db.ChangeTracker.Clear();
            var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(50000,wallet.Summary.DebtBalance);Assert.Equal(0,wallet.Summary.AvailableBalance);
            Assert.Equal(-50000,Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_DEBIT").ToArrayAsync()).Amount);
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(45000,wallet.Summary.AvailableBalance);Assert.Equal(0,wallet.Summary.DebtBalance);
            Assert.Equal(50000,Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="DEBT_OFFSET").ToArrayAsync()).OffsetAmount);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(today.AddDays(-9),today),default);
            Assert.Equal(5000,overview.Period["platformFee"]);Assert.Equal(50000,overview.Period["shopShippingCost"]);Assert.Equal(0,overview.Period["platformShippingCost"]);
            Assert.Empty(await db.Set<CarrierFeePayment>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task ClosedShippingMonthKeepsOriginalCostAndReceivesOnlyLinkedOpenPeriodInvoiceAdjustment()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("CLOSED-SHIPPING-HISTORY",0);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var month=new DateOnly(today.Year,today.Month,1);var previous=month.AddMonths(-1);
            var at=new DateTimeOffset(month.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).AddMinutes(-5).ToUniversalTime();
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Kind="OUTBOUND",Payer="PLATFORM",Reference="LEGACY-EXACT-INVOICE",EstimatedAmount=30000,ActualAmount=30000,ActualConfirmedAt=at,CreatedAt=at};
            db.Add(charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.ClosePeriodAsync(f.Admin.Id,new(previous,"CLOSE-SHIPPING-MONTH","Approved closed month; retain all original amounts"),default);db.ChangeTracker.Clear();
            await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,charge.Id,new(Guid.NewGuid(),20000,DateTimeOffset.UtcNow,"CORRECTED-GHN-INVOICE","GHN-CREDIT-NOTE","Actual lower carrier invoice; append a linked current-period correction"),default);db.ChangeTracker.Clear();
            var old=await f.Reports.OverviewAsync(f.Admin.Id,new(previous,month.AddDays(-1)),default);var current=await f.Reports.OverviewAsync(f.Admin.Id,new(month,today),default);
            Assert.Equal(30000,old.Period["shippingTotal"]);Assert.Equal(30000,old.Period["platformShippingCost"]);
            Assert.Equal(-10000,current.Period["shippingTotal"]);Assert.Equal(-10000,current.Period["platformShippingCost"]);
            Assert.Equal(20000,current.Balances["carrierPayable"]);
            Assert.Equal(30000,current.Balances["openingCarrierPayable"]);
            Assert.Equal(0,current.Balances["openingCarrierFeeRefundReceivable"]);
            var codDebts=await f.Reports.RecordsAsync(f.Admin.Id,"COD_DEBTS",new(month,today),default);
            Assert.All(codDebts.Items,r=>Assert.Equal("COD_RECEIVABLE",r.Type));
            Assert.Equal(current.Balances["codReceivable"],codDebts.Items.Sum(r=>r.Amount));
            Assert.Equal(30000,(await f.Reports.RecordsAsync(f.Admin.Id,"CHARGES",new(previous,month.AddDays(-1)),default)).Items.Sum(r=>r.Amount));
            Assert.Equal(-10000,(await f.Reports.RecordsAsync(f.Admin.Id,"CHARGES",new(month,today),default)).Items.Sum(r=>r.Amount));
            Assert.Equal(2,await db.Set<ShippingChargeEvent>().CountAsync());
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,charge.Id,new(Guid.NewGuid(),25000,at,"ILLEGAL-BACKDATE","OLD-CHARGE-PROOF","Cannot change a closed accounting month"),default));db.ChangeTracker.Clear();
            Assert.Equal(20000,(await db.Set<ShippingCharge>().SingleAsync()).ActualAmount);Assert.Equal(2,await db.Set<ShippingChargeEvent>().CountAsync());
        });
    }

    [Theory]
    [InlineData("COD")]
    [InlineData("MOMO")]
    public async Task UnknownShippingLiabilityDoesNotPreventPayingActualGhnInvoiceOrDeductShopFunds(string method)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("UNASSIGNED-GHN-INVOICE",method:method);
            var id=await f.Ledger.RecordChargeAsync(f.Admin.Id,new(data.Shipment.Id,"SURCHARGE","UNASSIGNED",20000,20000,"UNKNOWN-LIABILITY-INVOICE","Verified GHN invoice; responsibility remains under investigation"),default);db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var input=new CarrierFeePaymentInput(Guid.NewGuid(),day,day,20000,"BANK-UNKNOWN-LIABILITY",DateTimeOffset.UtcNow,[new(id,20000)],new("ghn.png","image/png",Proof),"Platform pays actual GHN invoice independently of liability",true);
            var paymentId=await f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            Assert.Equal(paymentId,await f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input,default));db.ChangeTracker.Clear();
            Assert.Equal(20000,(await db.Set<ShippingCharge>().SingleAsync()).CashPaidAmount);
            Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Amount!=0).ToArrayAsync());
            Assert.Equal(-20000,Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH").ToArrayAsync()).CashAmount);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day,day),default);Assert.Equal(0,overview.Period["platformFee"]);Assert.Equal(0,overview.Period["platformShippingCost"]);
        });
    }

    [Theory]
    [InlineData("RETURN_TO_SENDER")]
    [InlineData("CUSTOMER_RETURN")]
    public async Task ReturnQuoteCannotBecomeActualFeeOrShopDebtWithoutAnActualInvoice(string kind)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("RETURN-QUOTE-NOT-INVOICE");
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordChargeAsync(f.Admin.Id,new(data.Shipment.Id,kind,"SHOP",20000,null,"UNCONFIRMED-RETURN-QUOTE","Estimated return quote; no actual return service or invoice"),default));
            db.ChangeTracker.Clear();Assert.Empty(await db.Set<ShippingCharge>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
        });
    }
}
