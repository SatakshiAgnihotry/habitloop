using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;

namespace HabitLoop.ActivityService.Domain;

/// <summary>A user's habit with its schedule. Private to the user, not part of any community.</summary>
public sealed class Habit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public ActivityCategory Category { get; set; }

    public FrequencyType FrequencyType { get; set; }
    public List<DayOfWeek>? DaysOfWeek { get; set; }
    public short? TimesPerWeek { get; set; }
    public TimeOnly? PreferredTime { get; set; }

    /// <summary>Optional goal per session, e.g. 5 km. Unit: km | minutes | steps.</summary>
    public decimal? TargetValue { get; set; }
    public string? TargetUnit { get; set; }

    /// <summary>The user's local date when the habit was created. No logs before this date.</summary>
    public DateOnly StartDate { get; set; }

    public bool IsArchived { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public List<HabitChallengeLink> ChallengeLinks { get; set; } = [];

    /// <summary>The schedule as the shared contract record (not mapped to a column).</summary>
    public HabitSchedule Schedule
    {
        get => new(FrequencyType, DaysOfWeek?.ToList(), TimesPerWeek, PreferredTime);
        set
        {
            FrequencyType = value.FrequencyType;
            DaysOfWeek = value.DaysOfWeek?.ToList();
            TimesPerWeek = value.TimesPerWeek is { } n ? (short)n : null;
            PreferredTime = value.PreferredTime;
        }
    }
}

/// <summary>One Done/Missed entry for a habit on a date. At most one per habit per date.</summary>
public sealed class ActivityLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HabitId { get; set; }
    public Guid UserId { get; set; }

    /// <summary>The user's local calendar date.</summary>
    public DateOnly LogDate { get; set; }

    public LogStatus Status { get; set; }
    public LogSource Source { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Hour (0–23, user's timezone) when it was done. Null when the time is unknown or estimated.</summary>
    public short? LocalHour { get; set; }

    public decimal? Value { get; set; }
    public string? Unit { get; set; }

    /// <summary>Wearable logs only: partner key and the partner's event ID (unique together → idempotent).</summary>
    public string? Provider { get; set; }
    public string? ExternalEventId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A habit counts towards a challenge the user has joined.</summary>
public sealed class HabitChallengeLink
{
    public Guid HabitId { get; set; }
    public Guid ChallengeId { get; set; }
    public Guid CommunityId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Allowed habit target units.</summary>
public static class TargetUnits
{
    public const string Km = "km";
    public const string Minutes = "minutes";
    public const string Steps = "steps";

    public static IReadOnlyList<string> All { get; } = [Km, Minutes, Steps];
}
