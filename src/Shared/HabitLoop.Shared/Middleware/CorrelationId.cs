using HabitLoop.Shared.Tenancy;
using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace HabitLoop.Shared.Middleware;

/// <summary>
/// Reads <c>X-Correlation-Id</c> from the request (or creates one), adds it to every log line
/// as <c>CorrelationId</c>, and echoes it in the response header.
/// The same ID is copied onto outgoing HTTP calls and onto published events.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string ItemKey = "HabitLoop.CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HabitLoopHeaders.CorrelationId].ToString();
        var correlationId = IsUsable(incoming) ? incoming : Guid.NewGuid().ToString();

        context.Items[ItemKey] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HabitLoopHeaders.CorrelationId] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context);
        }
    }

    private static bool IsUsable(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 64 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_');
}

/// <summary>Gives services access to the current correlation ID.</summary>
public interface ICorrelationContext
{
    /// <summary>The current request's correlation ID, or a new one outside a request.</summary>
    string CorrelationId { get; }
}

public sealed class HttpCorrelationContext(IHttpContextAccessor accessor) : ICorrelationContext
{
    private readonly string _fallback = Guid.NewGuid().ToString();

    /// <summary>
    /// While an event is being handled: that event's ID (so the whole chain keeps one ID, also from SQS where there is
    /// no HTTP request). Otherwise the request's ID; otherwise a new one.
    /// </summary>
    public string CorrelationId =>
        CorrelationScope.Current
        ?? accessor.HttpContext?.Items[CorrelationIdMiddleware.ItemKey] as string
        ?? _fallback;
}

/// <summary>
/// Carries the correlation ID through work that has no HTTP request, e.g. an event read from SQS.
/// The event dispatcher opens a scope with the event's correlationId, so outgoing calls and new events keep it.
/// </summary>
public static class CorrelationScope
{
    private static readonly AsyncLocal<string?> CurrentId = new();

    public static string? Current => CurrentId.Value;

    public static IDisposable Begin(string? correlationId)
    {
        var previous = CurrentId.Value;
        CurrentId.Value = correlationId;
        return new Restore(previous);
    }

    private sealed class Restore(string? previous) : IDisposable
    {
        public void Dispose() => CurrentId.Value = previous;
    }
}

/// <summary>
/// Add to typed HttpClients (<c>.AddHttpMessageHandler&lt;CorrelationIdDelegatingHandler&gt;()</c>)
/// so service-to-service calls carry the same correlation ID.
/// </summary>
public sealed class CorrelationIdDelegatingHandler(ICorrelationContext correlation) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.Headers.Contains(HabitLoopHeaders.CorrelationId))
            request.Headers.Add(HabitLoopHeaders.CorrelationId, correlation.CorrelationId);
        return base.SendAsync(request, cancellationToken);
    }
}
