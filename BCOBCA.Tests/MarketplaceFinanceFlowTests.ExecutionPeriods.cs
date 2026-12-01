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
    [InlineData("WITHDRAWAL")]
    [InlineData("REFUND")]
    public async Task ExecutionCashUsesActualPaymentDayAndMatchesCashFlowAcrossRequestPeriods(string type)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db); await f.Initialize();
            var data = await f.Add("EXECUTION-PERIOD");
            var day = CommerceRules.VietnamDate(DateTimeOffset.UtcNow).AddDays(-3);
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
            var end = start.AddDays(1);
            var rows = new[] {
                (Book: 10000.50m, Cash: 10001m, Created: start.AddDays(-5), Completed: (DateTimeOffset?)start),
                (Book: 11000m, Cash: 11000m, Created: start.AddDays(-5), Completed: (DateTimeOffset?)end.AddTicks(-10)),
                (Book: 12000m, Cash: 12000m, Created: start.AddHours(1), Completed: (DateTimeOffset?)end),
                (Book: 13000m, Cash: 13000m, Created: start.AddDays(-5), Completed: (DateTimeOffset?)start.AddTicks(-10)),
                (Book: 14000m, Cash: 14000m, Created: start.AddHours(1), Completed: (DateTimeOffset?)null),
            };
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                if (type == "WITHDRAWAL")
                    db.Add(new ShopWithdrawal { StoreId = f.Shop.Id, IdempotencyKey = "period-" + i, RequestHash = "period-" + i,
                        Amount = row.Book, ActualCashAmount = row.Cash, RoundingDifference = row.Book - row.Cash,
                        Status = "PAID", TransferReference = "BANK-PERIOD-" + i, CreatedAt = row.Created, CompletedAt = row.Completed });
                else
                    db.Add(new Refund { PaymentId = data.Payment.Id, IdempotencyKey = "period-" + i, RequestHash = "period-" + i,
                        Amount = row.Book, ActualCashAmount = row.Cash, RoundingDifference = row.Book - row.Cash,
                        Status = "COMPLETED", ProviderRefundCode = "BANK-PERIOD-" + i, CreatedAt = row.Created, CompletedAt = row.Completed });
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var period = new FinancePeriod(day, day);
            var summary = await f.Reports.ExecutionSummaryAsync(f.Admin.Id, type, period, default);
            Assert.Equal(21001, summary.Paid);
            Assert.Equal(21001,(await f.Reports.ExecutionSummaryAsync(f.Admin.Id,type,period with{PaymentMethod=type=="WITHDRAWAL"?"BANK_TRANSFER":"COD"},default)).Paid);
            Assert.Equal(0,(await f.Reports.ExecutionSummaryAsync(f.Admin.Id,type,period with{PaymentMethod="MOMO"},default)).Paid);
            var cash = await f.Reports.RecordsAsync(f.Admin.Id, "CASH", period, default);
            Assert.Equal(2, cash.Items.Count);
            Assert.Equal(summary.Paid, -cash.Items.Sum(r => r.Amount));
            Assert.Equal(summary.Paid, (await f.Reports.ExecutionSummaryAsync(f.Admin.Id, type, period with { StoreId = f.Shop.Id }, default)).Paid);
            Assert.Equal(0, (await f.Reports.ExecutionSummaryAsync(f.Admin.Id, type, period with { StoreId = Guid.NewGuid() }, default)).Paid);
        });
    }
}
