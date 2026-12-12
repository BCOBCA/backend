using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using BCOBCA.API.Controllers;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using BCOBCA.DAL.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task HardeningHttpWalletRefundEnforcesAuthorizationAndOpenComplaintGate()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-HTTP");
            var refund = await db.Refunds.SingleAsync(r=>r.Id==data.RefundId);
            refund.Destination="USER_WALLET";refund.Status="APPROVED";refund.ReturnStage="APPROVED_REFUND";refund.ReturnReceivedAt=DateTimeOffset.UtcNow;
            var complaint = new OrderComplaint { UserId=f.Buyer.Id,OrderId=data.OrderId,RefundId=refund.Id,Subject="Cần admin kết luận trước khi chuyển tiền",InitiatorAccountId=f.BuyerAccount.Id };
            db.Add(complaint);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var builder=WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName="Testing",ApplicationName=typeof(RefundSettlementController).Assembly.FullName });
            builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddDbContext<ApplicationDbContext>(o=>o.UseNpgsql(db.Database.GetConnectionString()));
            builder.Services.AddScoped<ICommerceStore,CommerceStore>();builder.Services.AddScoped<IRefundSettlementService,RefundSettlementService>();
            builder.Services.AddScoped<AfterSalesService>();builder.Services.AddScoped<MarketplaceLedgerService>();builder.Services.AddScoped<IFinanceService,FinanceService>();
            builder.Services.AddSingleton<IAuthService>(DispatchProxy.Create<IAuthService,HardeningAuthProxy>());
            builder.Services.AddSingleton(new HardeningHttpActors(f.Admin.Id,f.BuyerAccount.Id,f.Owner.Id));
            builder.Services.AddAuthentication("Fixture").AddScheme<AuthenticationSchemeOptions,HardeningHttpAuthentication>("Fixture",_=>{});
            builder.Services.AddAuthorization();
            builder.Services.AddControllers().AddApplicationPart(typeof(RefundSettlementController).Assembly).ConfigureApplicationPartManager(m=>m.FeatureProviders.Add(new HardeningRefundControllerOnly()));
            await using var app=builder.Build();
            app.Use(async (context,next)=> { try { await next(); } catch(BusinessException e) { context.Response.StatusCode=e.StatusCode;await context.Response.WriteAsJsonAsync(new { message=e.Message }); } });
            app.UseAuthentication();app.UseAuthorization();app.MapControllers();await app.StartAsync();
            using var http=new HttpClient { BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()) };
            var url=$"/api/admin/refunds/{refund.Id}/complete-wallet";
            async Task<HttpStatusCode> Post(Guid? actor)
            {
                using var request=new HttpRequestMessage(HttpMethod.Post,url) { Content=JsonContent.Create(new { reason="Admin xác nhận hoàn vào ví qua HTTP" }) };
                if(actor!=null)request.Headers.Add("X-Fixture-Actor",actor.ToString());
                using var response=await http.SendAsync(request);return response.StatusCode;
            }
            try
            {
                Assert.Equal(HttpStatusCode.Unauthorized,await Post(null));
                Assert.Equal(HttpStatusCode.Forbidden,await Post(f.BuyerAccount.Id));Assert.Equal(HttpStatusCode.Forbidden,await Post(f.Owner.Id));
                Assert.Equal(HttpStatusCode.Conflict,await Post(f.Admin.Id));
                Assert.False(await db.Set<UserWalletTransaction>().AnyAsync(t=>t.ReferenceId==refund.Id));
                await db.Set<OrderComplaint>().Where(c=>c.Id==complaint.Id).ExecuteUpdateAsync(c=>c.SetProperty(x=>x.Status,"RESOLVED"));
                Assert.Equal(HttpStatusCode.OK,await Post(f.Admin.Id));Assert.Equal(HttpStatusCode.OK,await Post(f.Admin.Id));
                Assert.Equal(1,await db.Set<UserWalletTransaction>().CountAsync(t=>t.ReferenceId==refund.Id&&t.Type=="REFUND_CREDIT"));
                Assert.Equal("COMPLETED",await db.Refunds.Where(r=>r.Id==refund.Id).Select(r=>r.Status).SingleAsync());
            }
            finally { await app.StopAsync(); }
        });
    }
}

internal sealed record HardeningHttpActors(Guid Admin,Guid Buyer,Guid Shop);
internal sealed class HardeningHttpAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,ILoggerFactory logger,UrlEncoder encoder,HardeningHttpActors actors):AuthenticationHandler<AuthenticationSchemeOptions>(options,logger,encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if(!Guid.TryParse(Request.Headers["X-Fixture-Actor"],out var id)||id!=actors.Admin&&id!=actors.Buyer&&id!=actors.Shop)return Task.FromResult(AuthenticateResult.NoResult());
        var identity=new ClaimsIdentity([new Claim("sub",id.ToString()),new Claim(ClaimTypes.Role,id==actors.Admin?"Admin":"User")],"Fixture");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity),"Fixture")));
    }
}
internal sealed class HardeningRefundControllerOnly:IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts,ControllerFeature feature)
    {
        foreach(var controller in feature.Controllers.Where(c=>c.AsType()!=typeof(RefundSettlementController)).ToArray())feature.Controllers.Remove(controller);
    }
}
