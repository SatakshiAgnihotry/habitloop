using System.Globalization;

namespace HabitLoop.AnalyticsService.Storage;

/// <summary>
/// Key design of table <c>habitloop-analytics</c> (docs/contracts/database.md). Every key starts with the user or
/// the community, so a query can only ever read one user's or one community's data.
/// </summary>
public static class Keys
{
    public const string HabitPrefix = "HABIT#";
    public const string DayMarker = "#DAY#";
    public const string WeekPrefix = "WEEK#";
    public const string UserPrefix = "USER#";
    public const string Meta = "META";
    public const string Summary = "SUMMARY";

    public static string User(Guid userId) => $"USER#{userId}";
    public static string Habit(Guid habitId) => $"HABIT#{habitId}";

    /// <summary>One item per habit per day: what was logged.</summary>
    public static string HabitDay(Guid habitId, DateOnly date) => $"HABIT#{habitId}#DAY#{Date(date)}";

    public static string Challenge(Guid communityId, Guid challengeId) => $"COMMUNITY#{communityId}#CHALLENGE#{challengeId}";
    public static string Participant(Guid userId) => $"USER#{userId}";

    /// <summary>
    /// One marker per user, day and linked habit (the contract's <c>USER#&lt;userId&gt;#DAY#&lt;date&gt;</c> plus the habit,
    /// so two habits linked to one challenge can't overwrite each other). A day counts once if any marker is Done.
    /// </summary>
    public static string ParticipantDay(Guid userId, DateOnly date, Guid habitId) => $"USER#{userId}#DAY#{Date(date)}#HABIT#{habitId}";

    public static string Community(Guid communityId) => $"COMMUNITY#{communityId}";

    /// <summary>Cohorts: one item per logged habit-day in the community, under the week and the user.</summary>
    public static string CommunityWeekLog(DateOnly weekStart, Guid userId, Guid logId) =>
        $"WEEK#{Date(weekStart)}#USER#{userId}#LOG#{logId}";

    public static string Event(Guid eventId) => $"EVENT#{eventId}";
    public const string EventSk = "EVENT";

    public static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly ParseDate(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Splits "A#1#B#2" into pairs: ("A","1"), ("B","2").</summary>
    public static Dictionary<string, string> Parts(string key)
    {
        var parts = key.Split('#');
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i + 1 < parts.Length; i += 2)
            result[parts[i]] = parts[i + 1];
        return result;
    }
}
