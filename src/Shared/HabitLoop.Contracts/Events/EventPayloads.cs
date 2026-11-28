using System.Text.Json;
using HabitLoop.Shared.Domain;

namespace HabitLoop.Shared.Events;

/// <summary>A habit's schedule. Exactly one of the frequency fields applies, depending on <see cref="FrequencyType"/>.</summary>
/// <param name="DaysOfWeek">Only for <see cref="FrequencyType.SpecificDays"/>, e.g. ["Monday","Wednesday"].</param>
/// <param name="TimesPerWeek">Only for <see cref="FrequencyType.TimesPerWeek"/>, 1 to 7.</param>
/// <param name="PreferredTime">Local time of day the user plans to do it, "HH:mm". Optional.</param>
public sealed record HabitSchedule(
    FrequencyType FrequencyType,
    IReadOnlyList<DayOfWeek>? DaysOfWeek,
    int? TimesPerWeek,
    TimeOnly? PreferredTime);

/// <summary>A challenge a habit is linked to.</summary>
public sealed record ChallengeRef(Guid ChallengeId, Guid CommunityId);

/// <summary><c>habit.created</c> (Activity → Analytics)</summary>
public sealed record HabitCreatedPayload(
    Guid HabitId,
    string Name,
    ActivityCategory Category,
    HabitSchedule Schedule,
    decimal? TargetValue,
    string? TargetUnit,
    DateOnly StartDate);

/// <summary>Why a schedule changed.</summary>
public enum ScheduleChangeReason
{
    User,
    Recommendation,
}

/// <summary><c>habit.schedule.changed</c> (Activity → Analytics)</summary>
public sealed record HabitScheduleChangedPayload(
    Guid HabitId,
    HabitSchedule Schedule,
    HabitSchedule PreviousSchedule,
    ScheduleChangeReason Reason,
    Guid? RecommendationId);

/// <summary><c>habit.archived</c> (Activity → Analytics): stop counting this habit from now on.</summary>
public sealed record HabitArchivedPayload(Guid HabitId, DateOnly ArchivedOn);

/// <summary>
/// <c>activity.logged</c> (Activity → Analytics). Sent when a log is created or its status changes.
/// </summary>
/// <param name="Date">The user's local calendar date the log is for.</param>
/// <param name="PreviousStatus">Null for a new log; the old status if an existing log was changed.</param>
/// <param name="CompletedAt">When it was done (UTC). Null for Missed.</param>
/// <param name="LocalHour">Hour of day 0–23 in the user's timezone when done (for timing analytics). Null for Missed.</param>
/// <param name="Challenges">Challenges this habit is linked to, so Analytics can update challenge progress.</param>
public sealed record ActivityLoggedPayload(
    Guid LogId,
    Guid HabitId,
    ActivityCategory Category,
    DateOnly Date,
    LogStatus Status,
    LogStatus? PreviousStatus,
    LogSource Source,
    DateTimeOffset? CompletedAt,
    int? LocalHour,
    decimal? Value,
    string? Unit,
    IReadOnlyList<ChallengeRef> Challenges);

/// <summary><c>challenge.joined</c> (Challenge → Analytics). Envelope communityId is set.</summary>
public sealed record ChallengeJoinedPayload(
    Guid ChallengeId,
    string ChallengeName,
    ActivityCategory Category,
    string DisplayName,
    DateOnly StartDate,
    DateOnly EndDate,
    int TargetDays);

/// <summary>
/// <c>partner.event.received</c> (Integration → Lambda / local normalizer).
/// <see cref="Data"/> is the partner's original JSON body, unchanged.
/// </summary>
public sealed record PartnerEventReceivedPayload(
    Guid RawEventId,
    string Provider,
    string ExternalEventId,
    string ExternalUserId,
    Guid ConnectionId,
    JsonElement Data);

/// <summary><c>partner.event.normalized</c> (Lambda → Activity, Integration). Units are always km and minutes.</summary>
/// <param name="DeviceCategory">"Wrist" (watch/band), "Phone" or "Other".</param>
public sealed record PartnerEventNormalizedPayload(
    Guid RawEventId,
    string Provider,
    string ExternalEventId,
    ActivityCategory Category,
    string DeviceCategory,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    decimal? DistanceKm,
    int? DurationMinutes,
    int? Steps);

/// <summary><c>partner.event.rejected</c> (Lambda → Integration)</summary>
public sealed record PartnerEventRejectedPayload(
    Guid RawEventId,
    string Provider,
    string ExternalEventId,
    string Reason);

/// <summary><c>recommendation.accepted</c> (Recommendation → Analytics)</summary>
public sealed record RecommendationAcceptedPayload(
    Guid RecommendationId,
    RecommendationType Type,
    Guid? HabitId,
    Guid? ChallengeId,
    Guid? CommunityId);

/// <summary>Kinds of recommendation.</summary>
public enum RecommendationType
{
    /// <summary>Move the preferred time to a better window.</summary>
    Timing,

    /// <summary>Raise or lower times per week.</summary>
    Frequency,

    /// <summary>Swap a weekday that is mostly Missed for a stronger one.</summary>
    WeakWeekday,

    /// <summary>Join a public challenge that matches your interests (bonus).</summary>
    Challenge,

    /// <summary>Join a public community that matches your interests (bonus).</summary>
    Community,
}
