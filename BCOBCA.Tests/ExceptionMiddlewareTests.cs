using BCOBCA.API.Middlewares;
using BCOBCA.BLL.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;

namespace BCOBCA.Tests;

public sealed class ExceptionMiddlewareTests
{
    [Theory]
    [InlineData(200)] [InlineData(400)] [InlineData(401)] [InlineData(409)] [InlineData(503)]
    public async Task PayOsWebhookLogsStatusWithoutRequestOrExceptionSecrets(int status)
    {
        using var services = new ServiceCollection().AddOptions().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = "/api/payments/online/PAYOS/webhook";
        context.Request.Method = "POST";
        context.Request.QueryString = new QueryString("?secret=private-query");
        context.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("private-payload"));
        context.Response.Body = new MemoryStream();
        var logger = new CapturingLogger();
        await new ExceptionMiddleware(_ => status == 200 ? Task.CompletedTask
            : Task.FromException(new BusinessException("private-exception", status)), logger).InvokeAsync(context);
        Assert.Equal(status, context.Response.StatusCode);
        var entry = Assert.Single(logger.Entries, e => e.Message.Contains("PayOS webhook"));
        Assert.Contains($"HTTP {status}", entry.Message);
        Assert.Equal(status >= 400 ? LogLevel.Warning : LogLevel.Information, entry.Level);
        Assert.DoesNotContain("private", string.Join(" ", logger.Entries.Select(e => e.Message)));
    }

    private sealed class CapturingLogger : ILogger<ExceptionMiddleware>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, formatter(state, exception)));
    }

    [Theory]
    [InlineData("40001", 0)] [InlineData("40001", 1)] [InlineData("40001", 2)]
    [InlineData("40P01", 0)] [InlineData("40P01", 1)] [InlineData("40P01", 2)]
    public async Task WrappedDatabaseConflictsReturnRetryable409WithoutLeakingDetails(string sqlState, int wrappers)
    {
        Exception failure = new PostgresException("private database detail", "ERROR", "ERROR", sqlState);
        if (wrappers > 0) failure = new DbUpdateException("private SQL", failure);
        if (wrappers > 1) failure = new InvalidOperationException("transient failure", failure);
        Assert.True(DatabaseConflicts.IsConcurrency(failure));
        using var services = new ServiceCollection().AddOptions().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();
        await new ExceptionMiddleware(_ => Task.FromException(failure), NullLogger<ExceptionMiddleware>.Instance).InvokeAsync(context);
        Assert.Equal(409, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.DoesNotContain("private", body);
    }

    [Fact]
    public void UnrelatedDatabaseErrorsAreNotTreatedAsRetryableConflicts()
        => Assert.False(DatabaseConflicts.IsConcurrency(new InvalidOperationException("failure", new PostgresException("check violation", "ERROR", "ERROR", "23514"))));
}
