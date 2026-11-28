using HabitLoop.Shared.Domain;

namespace HabitLoop.AnalyticsService.Contracts;

public sealed record SummaryDto(OverallDto Overall, IReadOnlyList<HabitSummaryDto> Habits, IReadOnlyList<DayCountDto> Last30Days);

public sealed record OverallDto(int ActiveHabits, double CompletionPct30d, int DoneLast30d, int ScheduledLast30d, int BestCurrentStreak);

public sealed record HabitSummaryDto(
    Guid HabitId,
    string Name,
    ActivityCategory Category,
    int CurrentStreak,
    int LongestStreak,
    double CompletionPct30d,
    int DoneLast30d,
    int ScheduledLast30d,
    DateOnly? LastDoneDate);

public sealed record DayCountDto(DateOnly Date, int Done, int Scheduled);

/// <param name="Status">Done | Missed | NotScheduled</param>
public sealed record TrendPointDto(DateOnly Date, string Status);

public sealed record HourCountDto(int Hour, int Done);

public sealed record WeekdayStatsDto(DayOfWeek DayOfWeek, int Done, int Missed, double CompletionPct);

public sealed record HabitStatsDto(
    Guid HabitId,
    string Name,
    int CurrentStreak,
    int LongestStreak,
    double CompletionPct30d,
    IReadOnlyList<TrendPointDto> Trend,
    IReadOnlyList<HourCountDto> ByHourOfDay,
    IReadOnlyList<WeekdayStatsDto> ByWeekday);

public sealed record LeaderboardDto(
    Guid ChallengeId,
    Guid CommunityId,
    string ChallengeName,
    int TargetDays,
    IReadOnlyList<LeaderboardEntryDto> Entries);

public sealed record LeaderboardEntryDto(int Rank, Guid UserId, string DisplayName, int DaysCompleted, double ProgressPct, bool IsMe);

public sealed record CohortsDto(Guid CommunityId, IReadOnlyList<CohortWeekDto> Weeks, IReadOnlyList<CategoryCountDto> ByCategory);

public sealed record CohortWeekDto(DateOnly WeekStart, int ActiveMembers, int TotalDone, double AvgDonePerActiveMember);

public sealed record CategoryCountDto(ActivityCategory Category, int TotalDone);
