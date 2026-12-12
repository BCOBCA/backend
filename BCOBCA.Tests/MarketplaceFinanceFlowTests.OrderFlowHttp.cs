using System.Net;
using BCOBCA.API.Controllers;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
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
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task OrderFlowHttpCarrierRecheckEnforcesAdminAndQueuesWithoutCarrierCall()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("FLOW-HTTP-RECHECK",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var builder=WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName="Testing",ApplicationName=typeof(ShipmentReviewController).Assembly.FullName });
            builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddScoped(_ => new GhnFulfillmentService(f.Repo,new GhnQuoteClient(new HttpClient(new OrderFlowCarrierHandler(_ => throw new InvalidOperationException("Scheduling cannot contact the carrier."))),f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger));
            builder.Services.AddSingleton(new HardeningHttpActors(f.Admin.Id,f.BuyerAccount.Id,f.Owner.Id));
            builder.Services.AddAuthentication("Fixture").AddScheme<AuthenticationSchemeOptions,HardeningHttpAuthentication>("Fixture",_=>{});
            builder.Services.AddAuthorization();
            builder.Services.AddControllers().AddApplicationPart(typeof(ShipmentReviewController).Assembly).ConfigureApplicationPartManager(m=>m.FeatureProviders.Add(new OrderFlowShipmentControllerOnly()));
            await using var app=builder.Build();
            app.Use(async (context,next) => { try { await next(); } catch(BusinessException e) { context.Response.StatusCode=e.StatusCode;await context.Response.WriteAsJsonAsync(new { message=e.Message }); } });
            app.UseAuthentication();app.UseAuthorization();app.MapControllers();await app.StartAsync();
            using var http=new HttpClient { BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()) };
            async Task<HttpStatusCode> Post(Guid? actor)
            {
                using var request=new HttpRequestMessage(HttpMethod.Post,$"/api/admin/shipments/{data.Shipment.Id}/recheck");
                if(actor!=null)request.Headers.Add("X-Fixture-Actor",actor.ToString());
                using var response=await http.SendAsync(request);return response.StatusCode;
            }
            try
            {
                Assert.Equal(HttpStatusCode.Unauthorized,await Post(null));
                Assert.Equal(HttpStatusCode.Forbidden,await Post(f.BuyerAccount.Id));
                Assert.Equal(HttpStatusCode.Forbidden,await Post(f.Owner.Id));
                Assert.Equal(HttpStatusCode.OK,await Post(f.Admin.Id));
                Assert.Equal(HttpStatusCode.TooManyRequests,await Post(f.Admin.Id));
                Assert.Equal(1,await db.Set<AuditLog>().CountAsync(a=>a.EntityId==data.Shipment.Id&&a.Action=="REQUEST_GHN_RECHECK"));
                Assert.NotNull(await db.Shipments.Where(s=>s.Id==data.Shipment.Id).Select(s=>s.NextStatusCheckAt).SingleAsync());
                Assert.False(await db.PaymentTransactions.AnyAsync());
            }
            finally { await app.StopAsync(); }
        });
    }
}

internal sealed class OrderFlowShipmentControllerOnly:IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts,ControllerFeature feature)
    {
        foreach(var controller in feature.Controllers.Where(c=>c.AsType()!=typeof(ShipmentReviewController)).ToArray())feature.Controllers.Remove(controller);
    }
}
