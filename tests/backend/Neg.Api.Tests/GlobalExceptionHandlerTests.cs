using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Neg.Api.Tests;

public sealed class GlobalExceptionHandlerTests
{
    [Fact]
    public async Task Unhandled_exception_details_are_not_written_to_logs_or_response()
    {
        const string secret = "connection-password=do-not-log";
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddProblemDetails();
        using var provider = services.BuildServiceProvider();
        var logger = new CapturingLogger<GlobalExceptionHandler>();
        var handler = new GlobalExceptionHandler(logger, provider.GetRequiredService<IProblemDetailsService>());
        var context = new DefaultHttpContext();
        context.TraceIdentifier = "neg-trace-123";
        context.Request.Path = "/api/v1/private";
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException(secret),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();
        Assert.DoesNotContain(secret, body, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, string.Join("\n", logger.Messages), StringComparison.Ordinal);
        Assert.Contains("neg-trace-123", body, StringComparison.Ordinal);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
            if (exception is not null)
                Messages.Add(exception.ToString());
        }
    }
}
