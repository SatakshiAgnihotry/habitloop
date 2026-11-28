using HabitLoop.RecommendationService.Clients;
using HabitLoop.RecommendationService.Contracts;
using HabitLoop.RecommendationService.Data;
using HabitLoop.RecommendationService.Domain;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.RecommendationService.Services;

/// <summary>Runs the rules for a user, stores the results, and handles Accept / Dismiss.</summary>
public sealed class RecommendationsService(
    RecommendationDbContext db,
    IActivityDirectory activity,
    IUserDirectory users,
    IChallengeDirectory challenges,
    IEventBus events,
    EventFactory eventFactory,
    TimeProvider clock,
    ILogger<RecommendationsService> logger)
{
    /// <summary>A dismissed suggestion isn't made again for this long (api.md §6).</summary>
    public static readonly TimeSpan DismissCooldown = TimeSpan.FromDays(7);

    public async Task<IReadOnlyList<RecommendationDto>> ListAsync(Guid userId, RecommendationStatus? status, CancellationToken ct)
    {
        var query = db.Recommendations.AsNoTracking().Where(r => r.UserId == userId);
        if (status is { } s)
            query = query.Where(r => r.Status == s);
        var list = await query.ToListAsync(ct);
        return list.OrderBy(r => r.Status).ThenByDescending(r => r.CreatedAt).ThenBy(r => r.Title).Select(ToDto).ToList();
    }

    /// <summary><c>POST /refresh</c>: run the rules now and return all New suggestions.</summary>
    public async Task<IReadOnlyList<RecommendationDto>> RefreshAsync(Guid userId, CancellationToken ct)
    {
        await RunRulesAsync(userId, ct);
        return await ListAsync(userId, RecommendationStatus.New, ct);
    }

    /// <summary>
    /// One user at a time inside this process: a Refresh, a background run and an Accept for the same user take turns,
    /// so a run can't re-add a suggestion from the old schedule while Accept is changing it. Across ECS tasks the
    /// unique index on New suggestions is the safety net.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, SemaphoreSlim> UserGates = new();

    private static async Task<T> OneAtATimeAsync<T>(Guid userId, Func<Task<T>> work, CancellationToken ct)
    {
        var gate = UserGates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            return await work();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Gathers the user's data, runs the rules and syncs the table: New suggestions that no longer apply are removed,
    /// still-valid ones are refreshed (same ID), new ones are added unless dismissed in the last 7 days.
    /// </summary>
    public Task RunRulesAsync(Guid userId, CancellationToken ct) =>
        OneAtATimeAsync(userId, async () =>
        {
            await RunRulesCoreAsync(userId, ct);
            return true;
        }, ct);

    private async Task RunRulesCoreAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.GetUserAsync(userId, ct);
        if (user is null)
        {
            logger.LogWarning("RecommendationsSkipped {UserId}: user not found", userId);
            return;
        }
        var today = UserTime.Today(UserTime.FindZone(user.Timezone), clock);
        var habits = (await activity.GetHabitsAsync(userId, ct)).Where(h => !h.IsArchived && h.StartDate <= today).ToList();
        var lookback = Math.Max(RecommendationRules.TimingLookbackDays, RecommendationRules.WeekdayPeriodDays);
        var logs = habits.Count == 0 ? [] : await activity.GetLogsAsync(userId, today.AddDays(-lookback), today, ct);

        var categories = user.Interests.Concat(habits.Select(h => h.Category)).Distinct().ToList();
        var discoveredChallenges = await challenges.DiscoverChallengesAsync(userId, categories, ct);
        var discoveredCommunities = await challenges.DiscoverCommunitiesAsync(userId, categories, ct);

        var candidates = RecommendationRules.Evaluate(new RuleInput(
            today,
            habits.Select(h => new HabitInput(h.Id, h.Name, h.Category, h.Schedule, h.StartDate)).ToList(),
            logs.Select(l => new LogInput(l.HabitId, l.Date, l.Status, l.LocalHour)).ToList(),
            user.Interests.ToHashSet(),
            discoveredChallenges.Select(c => new ChallengeOption(c.Id, c.CommunityId, c.Name, c.Category, c.StartDate, c.EndDate,
                c.ParticipantCount)).ToList(),
            discoveredCommunities.Select(c => new CommunityOption(c.Id, c.Name, c.Category, c.MemberCount)).ToList()));

        await SyncAsync(userId, candidates, ct);
    }

    private async Task SyncAsync(Guid userId, IReadOnlyList<Candidate> candidates, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var existing = await db.Recommendations.Where(r => r.UserId == userId).ToListAsync(ct);
        var wanted = candidates
            .Where(c => !c.IsStarter || !existing.Any(r => r.Status == RecommendationStatus.Accepted && r.Key == c.Key))
            .GroupBy(c => c.Key).Select(g => g.First()).ToDictionary(c => c.Key);
        int added = 0, removed = 0;

        foreach (var stale in existing.Where(r => r.Status == RecommendationStatus.New && !wanted.ContainsKey(r.Key)))
        {
            db.Recommendations.Remove(stale);
            removed++;
        }

        foreach (var candidate in wanted.Values)
        {
            var current = existing.FirstOrDefault(r => r.Status == RecommendationStatus.New && r.Key == candidate.Key);
            if (current is not null)
            {
                Apply(current, candidate);
                continue;
            }
            var recentlyDismissed = existing.Any(r => r.Status == RecommendationStatus.Dismissed && r.Key == candidate.Key
                                                      && r.RespondedAt > now - DismissCooldown);
            if (recentlyDismissed)
                continue;

            var recommendation = new Recommendation
            {
                UserId = userId, Type = candidate.Type, HabitId = candidate.HabitId, ChallengeId = candidate.ChallengeId,
                CommunityId = candidate.CommunityId, Title = candidate.Title, Reason = candidate.Reason, CreatedAt = now,
            };
            Apply(recommendation, candidate);
            db.Recommendations.Add(recommendation);
            added++;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning("RecommendationsConflict {UserId}: {Error}", userId, ex.InnerException?.Message ?? ex.Message);
            return;
        }
        logger.LogInformation("RecommendationsRefreshed {UserId}: {Count} suggestions, {Added} new, {Removed} removed",
            userId, wanted.Count, added, removed);
    }

    private static void Apply(Recommendation r, Candidate c)
    {
        r.HabitName = c.HabitName;
        r.Title = Truncate(c.Title, 150);
        r.Reason = Truncate(c.Reason, 500);
        r.ProposedChange = c.Schedule is null ? null : new ProposedChange(c.Schedule);
    }

    /// <summary>
    /// Accept: Timing/Frequency/WeakWeekday → Activity sets the new schedule; Challenge/Community → Challenge adds the
    /// user. Then emits recommendation.accepted. 409 if not New, or if the target no longer allows it.
    /// </summary>
    public Task<RecommendationDto> AcceptAsync(Guid userId, string displayName, Guid id, CancellationToken ct) =>
        OneAtATimeAsync(userId, () => AcceptCoreAsync(userId, displayName, id, ct), ct);

    private async Task<RecommendationDto> AcceptCoreAsync(Guid userId, string displayName, Guid id, CancellationToken ct)
    {
        var recommendation = await FindNewAsync(userId, id, ct);
        var result = recommendation.Type switch
        {
            _ when Recommendation.ChangesSchedule(recommendation.Type) => await activity.UpdateScheduleAsync(
                recommendation.HabitId!.Value, userId, recommendation.ProposedChange!.Schedule, recommendation.Id, ct),
            RecommendationType.Challenge => await challenges.JoinChallengeAsync(recommendation.ChallengeId!.Value, userId, displayName, ct),
            RecommendationType.Community => await challenges.JoinCommunityAsync(recommendation.CommunityId!.Value, userId, displayName, ct),
            _ => ApplyResult.NoLongerPossible,
        };

        if (result == ApplyResult.NoLongerPossible)
        {
            db.Recommendations.Remove(recommendation);
            await db.SaveChangesAsync(ct);
            throw new ConflictException("This suggestion no longer applies, so it was removed.");
        }

        var now = clock.GetUtcNow();
        recommendation.Status = RecommendationStatus.Accepted;
        recommendation.RespondedAt = now;

        if (Recommendation.ChangesSchedule(recommendation.Type))
        {
            var outdated = await db.Recommendations
                .Where(r => r.UserId == userId && r.HabitId == recommendation.HabitId && r.Status == RecommendationStatus.New && r.Id != id)
                .ToListAsync(ct);
            db.Recommendations.RemoveRange(outdated.Where(r => Recommendation.ChangesSchedule(r.Type)));
        }
        await db.SaveChangesAsync(ct);
        await MarkDirtyAsync(db, userId, now, ct);

        logger.LogInformation("RecommendationAccepted {RecommendationId} {Type} for {UserId}", id, recommendation.Type, userId);
        await events.PublishAsync(eventFactory.Create(EventTypes.RecommendationAccepted, EventSources.Recommendation,
            new RecommendationAcceptedPayload(recommendation.Id, recommendation.Type, recommendation.HabitId,
                recommendation.ChallengeId, recommendation.CommunityId), userId, recommendation.CommunityId), ct);
        return ToDto(recommendation);
    }

    public Task<RecommendationDto> DismissAsync(Guid userId, Guid id, CancellationToken ct) =>
        OneAtATimeAsync(userId, () => DismissCoreAsync(userId, id, ct), ct);

    private async Task<RecommendationDto> DismissCoreAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var recommendation = await FindNewAsync(userId, id, ct);
        recommendation.Status = RecommendationStatus.Dismissed;
        recommendation.RespondedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        logger.LogInformation("RecommendationDismissed {RecommendationId} {Type} for {UserId}", id, recommendation.Type, userId);
        return ToDto(recommendation);
    }

    /// <summary>
    /// Asks the background worker to re-run the rules for this user soon (debounced). Saved on its own and retried,
    /// because the worker may be updating the same row; <paramref name="extra"/> (e.g. a processed_events row) is
    /// saved in the same transaction.
    /// </summary>
    public static async Task MarkDirtyAsync(RecommendationDbContext db, Guid userId, DateTimeOffset now, CancellationToken ct,
        Action<RecommendationDbContext>? extra = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            extra?.Invoke(db);
            var run = await db.Runs.FindAsync([userId], ct);
            if (run is null)
                db.Runs.Add(new RecommendationRun { UserId = userId, DirtySince = now });
            else
            {
                run.DirtySince = now;
                run.Version++;
            }
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException) when (attempt < 3)
            {
                db.ChangeTracker.Clear();   // someone else changed/created the row; read it again
            }
        }
    }

    private async Task<Recommendation> FindNewAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var recommendation = await db.Recommendations.FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId, ct)
                             ?? throw new NotFoundException("Recommendation not found.");
        if (recommendation.Status != RecommendationStatus.New)
            throw new ConflictException($"This suggestion was already {recommendation.Status.ToString().ToLowerInvariant()}.");
        return recommendation;
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    public static RecommendationDto ToDto(Recommendation r) =>
        new(r.Id, r.Type, r.HabitId, r.HabitName, r.ChallengeId, r.CommunityId, r.Title, r.Reason,
            r.ProposedChange is { } change ? new ProposedChangeDto(change.Schedule) : null,
            r.Status, r.CreatedAt, r.RespondedAt);
}
