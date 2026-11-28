using System.Globalization;
using System.Text.Json;
using HabitLoop.AnalyticsService.Storage;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;

namespace HabitLoop.AnalyticsService.Events;

/// <summary>
/// Keeps the analytics table up to date from Activity, Challenge and Recommendation events.
/// <para>
/// Idempotent twice over (events.md §5): an <c>EVENT#&lt;id&gt;</c> marker skips an event that was already handled,
/// and every write is conditional on the event's time (<c>v</c>), so a retry, a duplicate or an out-of-order
/// delivery can't overwrite newer data. The marker is written <b>after</b> the changes, so a crash half-way
/// is simply redone on the retry.
/// </para>
/// Totals (streaks, leaderboards, cohorts) are not stored as counters: they are worked out when read, from
/// one item per habit-day. That avoids lost updates when several events are handled at once.
/// </summary>
public sealed class AnalyticsEventHandler(IAnalyticsStore store, TimeProvider clock, ILogger<AnalyticsEventHandler> logger)
    : IEventHandler
{
    private static readonly TimeSpan MarkerLifetime = TimeSpan.FromDays(7);
    private const int MaxRevisionRetries = 5;

    public IReadOnlyCollection<string> EventTypes { get; } =
    [
        Shared.Events.EventTypes.HabitCreated,
        Shared.Events.EventTypes.HabitScheduleChanged,
        Shared.Events.EventTypes.HabitArchived,
        Shared.Events.EventTypes.ActivityLogged,
        Shared.Events.EventTypes.ChallengeJoined,
        Shared.Events.EventTypes.RecommendationAccepted,
    ];

    public async Task HandleAsync(EventEnvelope envelope, CancellationToken ct)
    {
        if (envelope.UserId is not { } userId)
        {
            logger.LogWarning("EventIgnored {EventType} {EventId}: no userId", envelope.Type, envelope.EventId);
            return;
        }
        if (await store.GetAsync(Keys.Event(envelope.EventId), Keys.EventSk, ct) is not null)
        {
            logger.LogInformation("EventDuplicate {EventType} {EventId} already handled", envelope.Type, envelope.EventId);
            return;
        }

        var version = envelope.OccurredAt.UtcTicks;   // 100 ns steps, so two quick changes never tie
        switch (envelope.Type)
        {
            case Shared.Events.EventTypes.HabitCreated:
                await OnHabitCreatedAsync(userId, envelope.GetPayload<HabitCreatedPayload>(), version, ct);
                break;
            case Shared.Events.EventTypes.HabitScheduleChanged:
                var changed = envelope.GetPayload<HabitScheduleChangedPayload>();
                await UpdateHabitAsync(userId, changed.HabitId, item => SetSchedule(item, changed.Schedule, version), ct);
                break;
            case Shared.Events.EventTypes.HabitArchived:
                var archived = envelope.GetPayload<HabitArchivedPayload>();
                await UpdateHabitAsync(userId, archived.HabitId, item => item.Strings["archivedOn"] = Keys.Date(archived.ArchivedOn), ct);
                break;
            case Shared.Events.EventTypes.ActivityLogged:
                await OnActivityLoggedAsync(userId, envelope.GetPayload<ActivityLoggedPayload>(), version, ct);
                break;
            case Shared.Events.EventTypes.ChallengeJoined:
                await OnChallengeJoinedAsync(userId, envelope, version, ct);
                break;
            case Shared.Events.EventTypes.RecommendationAccepted:
                await OnRecommendationAcceptedAsync(userId, envelope.GetPayload<RecommendationAcceptedPayload>(), ct);
                break;
        }

        await store.PutIfAbsentAsync(new StoreItem
        {
            Pk = Keys.Event(envelope.EventId),
            Sk = Keys.EventSk,
            Strings = { ["type"] = envelope.Type },
            Numbers = { [StoreItem.TtlAttribute] = clock.GetUtcNow().Add(MarkerLifetime).ToUnixTimeSeconds() },
        }, ct);
    }

    private Task OnHabitCreatedAsync(Guid userId, HabitCreatedPayload p, long version, CancellationToken ct) =>
        UpdateHabitAsync(userId, p.HabitId, item =>
        {
            item.Strings["name"] = p.Name;
            item.Strings["category"] = p.Category.ToString();
            item.Strings["startDate"] = Keys.Date(p.StartDate);
            item.Numbers["createdV"] = version;
            SetSchedule(item, p.Schedule, version);
        }, ct);

    /// <summary>A later schedule change wins even if habit.created arrives after it.</summary>
    private static void SetSchedule(StoreItem item, HabitSchedule schedule, long version)
    {
        if (item.N("scheduleV") is { } current && current >= version)
            return;
        item.Strings["schedule"] = JsonSerializer.Serialize(schedule, HabitLoopJson.Options);
        item.Numbers["scheduleV"] = version;
    }

    /// <summary>Read-modify-write of the habit item, retried if another event changed it at the same moment.</summary>
    private async Task UpdateHabitAsync(Guid userId, Guid habitId, Action<StoreItem> change, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var existing = await store.GetAsync(Keys.User(userId), Keys.Habit(habitId), ct);
            var item = existing?.Clone() ?? new StoreItem { Pk = Keys.User(userId), Sk = Keys.Habit(habitId) };
            change(item);
            if (await store.PutIfRevisionAsync(item, existing?.N(StoreItem.RevisionAttribute), ct))
                return;
            if (attempt >= MaxRevisionRetries)
                throw new InvalidOperationException($"Habit {habitId} kept changing; giving up so the event is retried.");
        }
    }

    private async Task OnActivityLoggedAsync(Guid userId, ActivityLoggedPayload p, long version, CancellationToken ct)
    {
        var status = p.Status.ToString();

        var day = new StoreItem
        {
            Pk = Keys.User(userId),
            Sk = Keys.HabitDay(p.HabitId, p.Date),
            Strings = { ["status"] = status, ["source"] = p.Source.ToString(), ["logId"] = p.LogId.ToString() },
            Numbers = { [StoreItem.VersionAttribute] = version },
        };
        if (p.Status == LogStatus.Done && p.LocalHour is { } hour)
            day.Numbers["localHour"] = hour;
        await store.PutIfNewerAsync(day, ct);

        foreach (var challenge in p.Challenges.DistinctBy(c => c.ChallengeId))
        {
            await store.PutIfNewerAsync(new StoreItem
            {
                Pk = Keys.Challenge(challenge.CommunityId, challenge.ChallengeId),
                Sk = Keys.ParticipantDay(userId, p.Date, p.HabitId),
                Strings = { ["status"] = status },
                Numbers = { [StoreItem.VersionAttribute] = version },
            }, ct);
        }

        var week = ScheduleCalendar.WeekStart(p.Date);
        foreach (var communityId in p.Challenges.Select(c => c.CommunityId).Distinct())
        {
            await store.PutIfNewerAsync(new StoreItem
            {
                Pk = Keys.Community(communityId),
                Sk = Keys.CommunityWeekLog(week, userId, p.LogId),
                Strings = { ["status"] = status, ["category"] = p.Category.ToString(), ["date"] = Keys.Date(p.Date) },
                Numbers = { [StoreItem.VersionAttribute] = version },
            }, ct);
        }
    }

    private async Task OnChallengeJoinedAsync(Guid userId, EventEnvelope envelope, long version, CancellationToken ct)
    {
        if (envelope.CommunityId is not { } communityId)
        {
            logger.LogWarning("EventIgnored {EventType} {EventId}: no communityId", envelope.Type, envelope.EventId);
            return;
        }
        var p = envelope.GetPayload<ChallengeJoinedPayload>();
        var pk = Keys.Challenge(communityId, p.ChallengeId);

        await store.PutIfNewerAsync(new StoreItem
        {
            Pk = pk,
            Sk = Keys.Meta,
            Strings =
            {
                ["challengeName"] = p.ChallengeName, ["category"] = p.Category.ToString(),
                ["startDate"] = Keys.Date(p.StartDate), ["endDate"] = Keys.Date(p.EndDate),
            },
            Numbers = { ["targetDays"] = p.TargetDays, [StoreItem.VersionAttribute] = version },
        }, ct);

        await store.PutIfNewerAsync(new StoreItem
        {
            Pk = pk,
            Sk = Keys.Participant(userId),
            Strings = { ["displayName"] = p.DisplayName, ["joinedAt"] = envelope.OccurredAt.ToString("O", CultureInfo.InvariantCulture) },
            Numbers = { [StoreItem.VersionAttribute] = version },
        }, ct);
    }

    /// <summary>User-level counters (contract item <c>USER#&lt;id&gt; / SUMMARY</c>), e.g. for a future "tips used" badge.</summary>
    private async Task OnRecommendationAcceptedAsync(Guid userId, RecommendationAcceptedPayload p, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var existing = await store.GetAsync(Keys.User(userId), Keys.Summary, ct);
            var item = existing?.Clone() ?? new StoreItem { Pk = Keys.User(userId), Sk = Keys.Summary };
            item.Numbers["recommendationsAccepted"] = (item.N("recommendationsAccepted") ?? 0) + 1;
            var perType = $"accepted{p.Type}";
            item.Numbers[perType] = (item.N(perType) ?? 0) + 1;
            if (await store.PutIfRevisionAsync(item, existing?.N(StoreItem.RevisionAttribute), ct))
                return;
            if (attempt >= MaxRevisionRetries)
                throw new InvalidOperationException("Summary kept changing; giving up so the event is retried.");
        }
    }
}
