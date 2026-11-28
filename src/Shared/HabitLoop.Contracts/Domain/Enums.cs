namespace HabitLoop.Shared.Domain;

/// <summary>
/// What kind of activity a habit, challenge or community is about.
/// Used for wearable matching, interests and interest-based recommendations.
/// </summary>
public enum ActivityCategory
{
    Running,
    Walking,
    Cycling,
    Swimming,
    Workout,
    Yoga,
    Meditation,
    Sleep,
    Reading,
    Hydration,
    Nutrition,
    Learning,
    Other,
}

/// <summary>The two habit log states.</summary>
public enum LogStatus
{
    Done,
    Missed,
}

/// <summary>Where a habit log came from.</summary>
public enum LogSource
{
    Manual,
    Wearable,
}

/// <summary>How often a habit is scheduled.</summary>
public enum FrequencyType
{
    /// <summary>Every day.</summary>
    Daily,

    /// <summary>On the listed weekdays only (<c>daysOfWeek</c>).</summary>
    SpecificDays,

    /// <summary>Any N days per week (<c>timesPerWeek</c>).</summary>
    TimesPerWeek,
}

/// <summary>Public: anyone can join. Private: invite code (community) or invite (challenge).</summary>
public enum Visibility
{
    Public,
    Private,
}
