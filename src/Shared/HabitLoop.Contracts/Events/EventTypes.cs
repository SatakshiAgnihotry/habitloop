namespace HabitLoop.Shared.Events;

/// <summary>All event type names (frozen in docs/contracts/events.md).</summary>
public static class EventTypes
{
    public const string HabitCreated = "habit.created";
    public const string HabitScheduleChanged = "habit.schedule.changed";
    public const string HabitArchived = "habit.archived";
    public const string ActivityLogged = "activity.logged";
    public const string ChallengeJoined = "challenge.joined";
    public const string PartnerEventReceived = "partner.event.received";
    public const string PartnerEventNormalized = "partner.event.normalized";
    public const string PartnerEventRejected = "partner.event.rejected";
    public const string RecommendationAccepted = "recommendation.accepted";

    public static IReadOnlyList<string> All { get; } =
    [
        HabitCreated, HabitScheduleChanged, HabitArchived, ActivityLogged, ChallengeJoined,
        PartnerEventReceived, PartnerEventNormalized, PartnerEventRejected, RecommendationAccepted,
    ];
}

/// <summary>Event source names: one per publisher. Used as the EventBridge Source.</summary>
public static class EventSources
{
    public const string User = "habitloop.user";
    public const string Activity = "habitloop.activity";
    public const string Challenge = "habitloop.challenge";
    public const string Integration = "habitloop.integration";
    public const string PartnerProcessor = "habitloop.partner-processor";
    public const string Recommendation = "habitloop.recommendation";
}
