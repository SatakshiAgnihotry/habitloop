namespace HabitLoop.Shared.Events;

/// <summary>
/// Publishes events. Services depend only on this interface.
/// Implementations: <c>EventBridgeEventBus</c> on AWS, <c>LocalEventBus</c>
/// (HTTP POST to the event-router) in Docker Compose. Selected by config <c>EventBus:Mode</c>.
/// </summary>
public interface IEventBus
{
    Task PublishAsync(EventEnvelope envelope, CancellationToken cancellationToken = default);
}

/// <summary>
/// Handles one or more event types. The same handler runs whether the event arrived from
/// an SQS poller (AWS) or the <c>POST /internal/events</c> endpoint (local).
/// Handlers must be idempotent: the same <see cref="EventEnvelope.EventId"/> can arrive more than once.
/// </summary>
public interface IEventHandler
{
    IReadOnlyCollection<string> EventTypes { get; }

    Task HandleAsync(EventEnvelope envelope, CancellationToken cancellationToken);
}
