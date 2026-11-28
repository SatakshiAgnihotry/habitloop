using HabitLoop.RecommendationService.Domain;
using HabitLoop.Shared.Events;

namespace HabitLoop.RecommendationService.Contracts;

/// <param name="Reason">The "why", e.g. "8 of your last 10 runs were done between 07:00 and 09:00."</param>
/// <param name="ProposedChange">The habit's full schedule after Accept; null for Challenge/Community.</param>
public sealed record RecommendationDto(
    Guid Id,
    RecommendationType Type,
    Guid? HabitId,
    string? HabitName,
    Guid? ChallengeId,
    Guid? CommunityId,
    string Title,
    string Reason,
    ProposedChangeDto? ProposedChange,
    RecommendationStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RespondedAt);

public sealed record ProposedChangeDto(HabitSchedule Schedule);
