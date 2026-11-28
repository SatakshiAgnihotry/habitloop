using System.ComponentModel.DataAnnotations;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;

namespace HabitLoop.ActivityService.Contracts;

public sealed record CreateHabitRequest
{
    [Required, MinLength(1), MaxLength(80)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; init; }

    [Required]
    public ActivityCategory? Category { get; init; }

    [Required]
    public HabitSchedule? Schedule { get; init; }

    /// <summary>Optional, together with <see cref="TargetUnit"/>: e.g. 5 km per session.</summary>
    public decimal? TargetValue { get; init; }

    /// <summary>km | minutes | steps</summary>
    public string? TargetUnit { get; init; }

    /// <summary>
    /// Optional: the first day the habit counts, in the user's timezone. Default today. At most
    /// <see cref="MaxBackdateDays"/> days back and never in the future. Lets the seed data (and a user who
    /// already started) log past days.
    /// </summary>
    public DateOnly? StartDate { get; init; }

    public const int MaxBackdateDays = 60;
}

/// <summary>Same as <see cref="CreateHabitRequest"/> without the schedule (that has its own endpoint).</summary>
public sealed record UpdateHabitRequest
{
    [Required, MinLength(1), MaxLength(80)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; init; }

    [Required]
    public ActivityCategory? Category { get; init; }

    public decimal? TargetValue { get; init; }
    public string? TargetUnit { get; init; }
}

public sealed record HabitDto(
    Guid Id,
    string Name,
    string? Description,
    ActivityCategory Category,
    HabitSchedule Schedule,
    decimal? TargetValue,
    string? TargetUnit,
    DateOnly StartDate,
    bool IsArchived,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ChallengeRef> LinkedChallenges);

public sealed record LogRequest
{
    /// <summary>The user's local date. Not in the future, not before the habit's start date.</summary>
    [Required]
    public DateOnly? Date { get; init; }

    [Required]
    public LogStatus? Status { get; init; }

    /// <summary>
    /// Optional. Default for Done: now if the date is today; 12:00 local time for a past date (estimated, so
    /// localHour stays null and timing analytics ignore it). Always null for Missed.
    /// </summary>
    public DateTimeOffset? CompletedAt { get; init; }
}

public sealed record ActivityLogDto(
    Guid Id,
    Guid HabitId,
    DateOnly Date,
    LogStatus Status,
    LogSource Source,
    DateTimeOffset? CompletedAt,
    int? LocalHour,
    decimal? Value,
    string? Unit,
    string? Provider);

public sealed record TodayDto(DateOnly Date, IReadOnlyList<TodayItemDto> Items);

/// <param name="Status">Done, Missed, or null when not logged yet.</param>
/// <param name="WeekProgress">Only for TimesPerWeek habits.</param>
public sealed record TodayItemDto(
    Guid HabitId,
    string Name,
    ActivityCategory Category,
    TimeOnly? PreferredTime,
    bool IsScheduledToday,
    LogStatus? Status,
    Guid? LogId,
    LogSource? Source,
    WeekProgressDto? WeekProgress);

public sealed record WeekProgressDto(int Done, int Target);

/// <summary>Body of <c>PUT /internal/habits/{habitId}/schedule</c> (Recommendation "Accept").</summary>
public sealed record InternalScheduleRequest
{
    [Required]
    public Guid? UserId { get; init; }

    [Required]
    public HabitSchedule? Schedule { get; init; }

    public Guid? RecommendationId { get; init; }
}
