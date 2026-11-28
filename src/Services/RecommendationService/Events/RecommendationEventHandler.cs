using HabitLoop.RecommendationService.Data;
using HabitLoop.RecommendationService.Services;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Persistence;

namespace HabitLoop.RecommendationService.Events;

/// <summary>
/// Background recalculation. A log, schedule change,
/// archive or challenge join only marks the user as "dirty"; <see cref="RecommendationWorker"/> re-runs the rules
/// once the user has been quiet for a moment. Idempotent: processed_events row in the same transaction (events.md §5).
/// </summary>
public sealed class RecommendationEventHandler(
    RecommendationDbContext db,
    TimeProvider clock,
    ILogger<RecommendationEventHandler> logger) : IEventHandler
{
    public IReadOnlyCollection<string> EventTypes { get; } =
    [
        Shared.Events.EventTypes.ActivityLogged,
        Shared.Events.EventTypes.HabitScheduleChanged,
        Shared.Events.EventTypes.HabitArchived,
        Shared.Events.EventTypes.ChallengeJoined,
    ];

    public async Task HandleAsync(EventEnvelope envelope, CancellationToken ct)
    {
        if (envelope.UserId is not { } userId)
            return;
        if (await db.ProcessedEvents.IsProcessedAsync(envelope.EventId, ct))
        {
            logger.LogInformation("EventDuplicate {EventType} {EventId} already handled", envelope.Type, envelope.EventId);
            return;
        }

        var now = clock.GetUtcNow();
        await RecommendationsService.MarkDirtyAsync(db, userId, now, ct,
            extra: context => context.ProcessedEvents.Add(ProcessedEvent.For(envelope, now)));
    }
}
