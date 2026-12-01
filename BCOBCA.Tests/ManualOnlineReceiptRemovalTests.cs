using BCOBCA.API.Controllers;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BCOBCA.Tests;

public sealed class ManualOnlineReceiptRemovalTests
{
    [Fact]
    public void AdminCannotPostManualOnlineReceipts()
    {
        var posts = typeof(MarketplaceFinanceController).GetMethods()
            .SelectMany(method => method.GetCustomAttributes(typeof(HttpPostAttribute), false))
            .Cast<HttpPostAttribute>();
        Assert.DoesNotContain(posts, post => post.Template == "receipts");
    }
}
