using HabitLoop.IntegrationService.Data;
using HabitLoop.IntegrationService.Domain;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.IntegrationService.Events;

/// <summary>
/// Step 5b of the event flow: when the Lambda/normalizer has decided, update the raw event's status so the
/// Integrations page shows Processed or Rejected (with the reason). Idempotent through processed_events.
/// </summary>
public sealed class RawEventStatusHandler(IntegrationDbContext db, TimeProvider clock, ILogger<RawEventStatusHandler> logger)
    : IEventHandler
{
    private const int MaxReasonLength = 300;

    public IReadOnlyCollection<string> EventTypes { get; } =
        [Shared.Events.EventTypes.PartnerEventNormalized, Shared.Events.EventTypes.PartnerEventRejected];

    public async Task HandleAsync(EventEnvelope envelope, CancellationToken ct)
    {
        if (await db.ProcessedEvents.IsProcessedAsync(envelope.EventId, ct))
            return;

        Guid rawEventId;
        RawEventStatus status;
        string? reason = null;
        if (envelope.Type == Shared.Events.EventTypes.PartnerEventNormalized)
        {
            rawEventId = envelope.GetPayload<PartnerEventNormalizedPayload>().RawEventId;
            status = RawEventStatus.Processed;
        }
        else
        {
            var rejected = envelope.GetPayload<PartnerEventRejectedPayload>();
            (rawEventId, status, reason) = (rejected.RawEventId, RawEventStatus.Rejected, rejected.Reason);
        }

        var now = clock.GetUtcNow();
        var raw = await db.RawEvents.FirstOrDefaultAsync(r => r.Id == rawEventId, ct);
        if (raw is null)
        {
            logger.LogWarning("RawEventMissing {RawEventId} for {EventType}", rawEventId, envelope.Type);
        }
        else if (raw.Status == RawEventStatus.Received)
        {
            raw.Status = status;
            raw.RejectionReason = reason is { Length: > MaxReasonLength } ? reason[..MaxReasonLength] : reason;
            raw.ProcessedAt = now;
            logger.LogInformation("RawEventStatusChanged {RawEventId} → {Status} {Reason}", raw.Id, status, reason);
        }

        db.ProcessedEvents.Add(ProcessedEvent.For(envelope, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            logger.LogWarning("EventDuplicate {EventId} lost a race", envelope.EventId);
        }
    }
}
