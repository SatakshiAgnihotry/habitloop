using System.Net.Http.Json;
using System.Text.Json;
using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;
using HabitLoop.Shared.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HabitLoop.Shared.Messaging;

/// <summary>Settings from the <c>EventBus</c> config section (docs/contracts/conventions.md §9).</summary>
public sealed class EventBusOptions
{
    public const string SectionName = "EventBus";

    /// <summary><c>Local</c> (POST to the event-router), <c>EventBridge</c> (AWS) or <c>None</c> (events are only logged).</summary>
    public string Mode { get; set; } = EventBusModes.None;

    /// <summary>Local mode: base URL of the event-router, e.g. <c>http://event-router:8080</c>.</summary>
    public string LocalRouterUrl { get; set; } = string.Empty;

    /// <summary>EventBridge mode: the custom bus name, e.g. <c>habitloop-bus</c>.</summary>
    public string BusName { get; set; } = "habitloop-bus";
}

public static class EventBusModes
{
    public const string Local = "Local";
    public const string EventBridge = "EventBridge";
    public const string None = "None";
}

/// <summary>Docker Compose: sends the envelope to the event-router (<c>POST /events</c>), which plays EventBridge + SQS + Lambda.</summary>
public sealed class LocalEventBus(HttpClient http) : IEventBus
{
    public async Task PublishAsync(EventEnvelope envelope, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "events")
        {
            Content = JsonContent.Create(envelope, options: HabitLoopJson.Options),
        };
        if (envelope.CorrelationId is { } correlationId)
            request.Headers.TryAddWithoutValidation(HabitLoopHeaders.CorrelationId, correlationId);

        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}

/// <summary>AWS: <c>PutEvents</c> on the custom bus. Source = envelope.source, DetailType = envelope.type, Detail = envelope JSON.</summary>
public sealed class EventBridgeEventBus(IAmazonEventBridge eventBridge, IOptions<EventBusOptions> options) : IEventBus
{
    public async Task PublishAsync(EventEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var response = await eventBridge.PutEventsAsync(new PutEventsRequest
        {
            Entries =
            [
                new PutEventsRequestEntry
                {
                    EventBusName = options.Value.BusName,
                    Source = envelope.Source,
                    DetailType = envelope.Type,
                    Detail = JsonSerializer.Serialize(envelope, HabitLoopJson.Options),
                    Time = envelope.OccurredAt.UtcDateTime,
                },
            ],
        }, cancellationToken);

        if (response.FailedEntryCount is > 0)
        {
            var entry = response.Entries?.FirstOrDefault(e => !string.IsNullOrEmpty(e.ErrorCode));
            throw new InvalidOperationException(
                $"EventBridge rejected the event: {entry?.ErrorCode} {entry?.ErrorMessage}".Trim());
        }
    }
}

/// <summary>Used when <c>EventBus:Mode</c> is <c>None</c> (unit tests, plain <c>dotnet run</c>): nothing is sent.</summary>
public sealed class NullEventBus : IEventBus
{
    public Task PublishAsync(EventEnvelope envelope, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>
/// The <see cref="IEventBus"/> services actually get. It wraps the real bus and <b>never throws</b>:
/// the user's action still succeeds if the event can't be sent.
/// Success logs <c>EventPublished</c>, failure logs <c>EventFailed</c> (a CloudWatch metric filter can alarm on it).
/// </summary>
public sealed class LoggingEventBus(IEventBus inner, string mode, ILogger<LoggingEventBus> logger) : IEventBus
{
    public async Task PublishAsync(EventEnvelope envelope, CancellationToken cancellationToken = default)
    {
        try
        {
            await inner.PublishAsync(envelope, cancellationToken);
            logger.LogInformation("EventPublished {EventType} {EventId} via {EventBusMode}", envelope.Type, envelope.EventId, mode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "EventFailed {EventType} {EventId} could not be published via {EventBusMode}",
                envelope.Type, envelope.EventId, mode);
        }
    }
}
