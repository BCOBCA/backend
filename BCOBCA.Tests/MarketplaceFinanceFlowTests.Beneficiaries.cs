using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task MarketplaceBeneficiaryVerificationIsPrivateImmutableAndOwnedWithoutAffiliateRegistration()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var service=new MarketplaceBankingService(f.Repo,f.Config);
            var input=new MarketplaceBankInput(Guid.NewGuid(),"SHOP_WITHDRAWAL",f.Shop.Id,new("Test Bank","123456789012","SHOP OWNER"),"Tài khoản nhận tiền của shop");
            await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(f.BuyerAccount.Id,input,default));
            var id=await service.CreateAsync(f.Owner.Id,input,default);Assert.Equal(id,await service.CreateAsync(f.Owner.Id,input,default));db.ChangeTracker.Clear();
            var saved=await db.Set<MarketplaceBankAccount>().SingleAsync();Assert.DoesNotContain("123456789012",saved.DetailsEncrypted);Assert.Equal("PENDING",saved.Status);
            await Assert.ThrowsAsync<BusinessException>(()=>service.DetailsAsync(f.BuyerAccount.Id,id,default));
            Assert.Equal("123456789012",(await service.DetailsAsync(f.Owner.Id,id,default)).AccountNumber);
            await Assert.ThrowsAsync<BusinessException>(()=>service.ReviewAsync(f.Owner.Id,id,new("VERIFIED","Kiểm tra thông tin ngân hàng",true,new("proof.png","image/png",Proof),saved.Revision),default));
            await Assert.ThrowsAsync<BusinessException>(()=>service.ReviewAsync(f.Admin.Id,id,new("VERIFIED","Kiểm tra thông tin ngân hàng",false,new("proof.png","image/png",Proof),saved.Revision),default));
            var approved=await service.ReviewAsync(f.Admin.Id,id,new("VERIFIED","Đã đối chiếu quyền sở hữu tài khoản",true,new("proof.png","image/png",Proof),saved.Revision),default);db.ChangeTracker.Clear();
            Assert.Equal("VERIFIED",approved.Status);Assert.Equal(f.Admin.Id,(await db.Set<MarketplaceBankAccount>().SingleAsync()).VerifiedByAccountId);
            var proof=await db.Set<MarketplaceFinancialProof>().SingleAsync();
            await Assert.ThrowsAsync<BusinessException>(()=>service.ProofAsync(f.BuyerAccount.Id,proof.Id,default));
            Assert.Equal(Proof,(await service.ProofAsync(f.Owner.Id,proof.Id,default)).Content);
            await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(f.Owner.Id,input with{Details=new("Other Bank","999999999999","OTHER PERSON")},default));
            Assert.Empty(await db.Set<AffiliateProfile>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
        });
    }
}
