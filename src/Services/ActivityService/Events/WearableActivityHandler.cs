using HabitLoop.ActivityService.Clients;
using HabitLoop.ActivityService.Data;
using HabitLoop.ActivityService.Domain;
using HabitLoop.ActivityService.Services;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.ActivityService.Events;

/// <summary>
/// Step 5 of the event flow: a normalized wearable workout becomes a habit log (rule in docs/contracts/api.md §2).
///  1. Find the user's active habits with the same category; prefer one scheduled that day, then the oldest.
///  2. Date = local date of <c>startedAt</c> in the user's timezone.
///  3. If the habit has a target in a unit the event provides and the value is below it, nothing is logged.
///  4. Otherwise log Done (source Wearable, completedAt = the workout's end time). An existing Done stays as is;
///     an existing Missed becomes Done.
/// Idempotent twice over: processed_events (same eventId) and the unique (provider, external_event_id) index.
/// </summary>
public sealed class WearableActivityHandler(
    ActivityDbContext db,
    IUserDirectory users,
    LogsService logs,
    TimeProvider clock,
    ILogger<WearableActivityHandler> logger) : IEventHandler
{
    public IReadOnlyCollection<string> EventTypes { get; } = [Shared.Events.EventTypes.PartnerEventNormalized];

    public async Task HandleAsync(EventEnvelope envelope, CancellationToken ct)
    {
        if (await db.ProcessedEvents.IsProcessedAsync(envelope.EventId, ct))
        {
            logger.LogInformation("EventDuplicate {EventId} already processed", envelope.EventId);
            return;
        }

        var e = envelope.GetPayload<PartnerEventNormalizedPayload>();
        var outcome = await TryLogAsync(envelope, e, ct);

        db.ProcessedEvents.Add(ProcessedEvent.For(envelope, clock.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(ct); // the log (if any) and the processed marker in ONE transaction
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning("EventDuplicate {EventId} lost a race: {Error}", envelope.EventId, ex.InnerException?.Message ?? ex.Message);
            return;
        }

        if (outcome is { } result)
        {
            logger.LogInformation("WearableActivityLogged {LogId} for {HabitId} on {Date} from {ExternalEventId}",
                result.Log.Id, result.Habit.Id, result.Log.LogDate, e.ExternalEventId);
            await logs.PublishLoggedAsync(result.Habit, result.Log, result.PreviousStatus, ct);
        }
    }

    private async Task<(Habit Habit, ActivityLog Log, LogStatus? PreviousStatus)?> TryLogAsync(
        EventEnvelope envelope, PartnerEventNormalizedPayload e, CancellationToken ct)
    {
        if (envelope.UserId is not { } userId)
        {
            logger.LogWarning("WearableEventSkipped {ExternalEventId}: the event has no userId", e.ExternalEventId);
            return null;
        }

        if (await db.Logs.AnyAsync(l => l.Provider == e.Provider && l.ExternalEventId == e.ExternalEventId, ct))
        {
            logger.LogInformation("WearableEventSkipped {ExternalEventId}: already logged", e.ExternalEventId);
            return null;
        }

        var zone = await users.GetTimeZoneAsync(userId, ct);
        var date = UserTime.LocalDate(e.StartedAt, zone);
        if (date > UserTime.Today(zone, clock))
        {
            logger.LogInformation("WearableEventSkipped {ExternalEventId}: {Date} is in the future", e.ExternalEventId, date);
            return null;
        }

        var candidates = await db.Habits.Include(h => h.ChallengeLinks)
            .Where(h => h.UserId == userId && !h.IsArchived && h.Category == e.Category && h.StartDate <= date)
            .OrderBy(h => h.CreatedAt)
            .ToListAsync(ct);
        var habit = candidates.FirstOrDefault(h => ScheduleRules.IsScheduledOn(h.Schedule, date)) ?? candidates.FirstOrDefault();
        if (habit is null)
        {
            logger.LogInformation("WearableEventUnmatched {ExternalEventId}: no active {Category} habit", e.ExternalEventId, e.Category);
            return null;
        }

        var (value, unit) = PickMeasurement(habit, e);
        if (habit.TargetValue is { } target && habit.TargetUnit == unit && value < target)
        {
            logger.LogInformation("WearableEventBelowTarget {ExternalEventId}: {Value} {Unit} < {Target} for {HabitId}",
                e.ExternalEventId, value, unit, target, habit.Id);
            return null;
        }

        var now = clock.GetUtcNow();
        var log = await db.Logs.FirstOrDefaultAsync(l => l.HabitId == habit.Id && l.LogDate == date, ct);
        LogStatus? previous = null;
        if (log is { Status: LogStatus.Done })
        {
            logger.LogInformation("WearableEventSkipped {ExternalEventId}: {HabitId} is already Done on {Date}",
                e.ExternalEventId, habit.Id, date);
            return null;
        }

        if (log is null)
        {
            log = new ActivityLog { HabitId = habit.Id, UserId = userId, LogDate = date, CreatedAt = now };
            db.Logs.Add(log);
        }
        else
        {
            previous = log.Status; // Missed → Done
        }

        log.Status = LogStatus.Done;
        log.Source = LogSource.Wearable;
        log.CompletedAt = e.EndedAt;
        log.LocalHour = UserTime.LocalHour(e.EndedAt, zone);
        log.Value = value;
        log.Unit = unit;
        log.Provider = e.Provider;
        log.ExternalEventId = e.ExternalEventId;
        log.UpdatedAt = now;
        return (habit, log, previous);
    }

    /// <summary>The value in the habit's target unit if the event has it; else distance, else minutes, else steps.</summary>
    private static (decimal? Value, string? Unit) PickMeasurement(Habit habit, PartnerEventNormalizedPayload e)
    {
        decimal? ValueIn(string unit) => unit switch
        {
            TargetUnits.Km => e.DistanceKm,
            TargetUnits.Minutes => e.DurationMinutes,
            TargetUnits.Steps => e.Steps,
            _ => null,
        };

        if (habit.TargetUnit is { } targetUnit && ValueIn(targetUnit) is { } inTargetUnit)
            return (inTargetUnit, targetUnit);

        foreach (var unit in TargetUnits.All)
        {
            if (ValueIn(unit) is { } v)
                return (v, unit);
        }
        return (null, null);
    }
}
