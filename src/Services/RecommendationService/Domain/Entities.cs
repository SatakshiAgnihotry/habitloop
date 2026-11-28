using System.Text.Json;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;

namespace HabitLoop.RecommendationService.Domain;

/// <summary>Service-local enum (conventions.md §4).</summary>
public enum RecommendationStatus
{
    New,
    Accepted,
    Dismissed,
}

/// <summary>Table <c>recommendations</c> (docs/contracts/database.md).</summary>
public sealed class Recommendation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public RecommendationType Type { get; set; }
    public Guid? HabitId { get; set; }

    /// <summary>Copied from Activity when the rule ran (so the list needs no extra call).</summary>
    public string? HabitName { get; set; }

    public Guid? ChallengeId { get; set; }
    public Guid? CommunityId { get; set; }
    public required string Title { get; set; }
    public required string Reason { get; set; }

    /// <summary>jsonb <c>{ "schedule": HabitSchedule }</c>, null for Challenge/Community.</summary>
    public string? ProposedChangeJson { get; set; }

    public RecommendationStatus Status { get; set; } = RecommendationStatus.New;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }

    public ProposedChange? ProposedChange
    {
        get => ProposedChangeJson is null ? null : JsonSerializer.Deserialize<ProposedChange>(ProposedChangeJson, HabitLoopJson.Options);
        set => ProposedChangeJson = value is null ? null : JsonSerializer.Serialize(value, HabitLoopJson.Options);
    }

    public (RecommendationType, Guid?, Guid?, Guid?) Key => (Type, HabitId, ChallengeId, CommunityId);

    public static bool ChangesSchedule(RecommendationType type) =>
        type is RecommendationType.Timing or RecommendationType.Frequency or RecommendationType.WeakWeekday;
}

/// <summary>The change Accept will make: the habit's full new schedule.</summary>
public sealed record ProposedChange(HabitSchedule Schedule);

/// <summary>
/// Table <c>recommendation_runs</c>: one row per user. Events set <see cref="DirtySince"/>; the
/// background worker re-runs the rules once the user has been quiet for a few seconds (so a burst of logs, e.g.
/// the seed data, causes one run instead of hundreds).
/// </summary>
public sealed class RecommendationRun
{
    public Guid UserId { get; set; }
    public DateTimeOffset? DirtySince { get; set; }
    public DateTimeOffset? LastRunAt { get; set; }

    /// <summary>Optimistic concurrency, so two ECS tasks never run the same user at once.</summary>
    public int Version { get; set; }
}
