using System.Text.Json;
using HabitLoop.Shared.Json;

namespace HabitLoop.Shared.Events;

/// <summary>
/// Every event in HabitLoop uses this envelope (frozen in docs/contracts/events.md).
/// On AWS it is the EventBridge <c>detail</c>; locally it is the HTTP body the event-router sends.
/// </summary>
public sealed record EventEnvelope
{
    /// <summary>Unique per event. Consumers use it for idempotency (process each ID once).</summary>
    public Guid EventId { get; init; } = Guid.NewGuid();

    /// <summary>One of <see cref="EventTypes"/>, e.g. "activity.logged". Also the EventBridge DetailType.</summary>
    public required string Type { get; init; }

    /// <summary>One of <see cref="EventSources"/>, e.g. "habitloop.activity". Also the EventBridge Source.</summary>
    public required string Source { get; init; }

    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>The user the event is about (null only if truly unknown).</summary>
    public Guid? UserId { get; init; }

    /// <summary>The community (tenant) if the event belongs to one, otherwise null.</summary>
    public Guid? CommunityId { get; init; }

    /// <summary>Copied from the request's X-Correlation-Id so logs can be joined across services.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Event-specific data; see the payload records in <c>EventPayloads.cs</c>.</summary>
    public JsonElement Payload { get; init; }

    public static EventEnvelope Create<TPayload>(
        string type,
        string source,
        TPayload payload,
        Guid? userId,
        Guid? communityId = null,
        string? correlationId = null) => new()
    {
        Type = type,
        Source = source,
        UserId = userId,
        CommunityId = communityId,
        CorrelationId = correlationId,
        Payload = JsonSerializer.SerializeToElement(payload, HabitLoopJson.Options),
    };

    public TPayload GetPayload<TPayload>() =>
        Payload.Deserialize<TPayload>(HabitLoopJson.Options)
        ?? throw new JsonException($"Event {EventId} ({Type}) has an empty payload.");
}
