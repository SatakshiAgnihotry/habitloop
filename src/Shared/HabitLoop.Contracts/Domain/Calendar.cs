using HabitLoop.Shared.Events;

namespace HabitLoop.Shared.Domain;

/// <summary>Converts between UTC instants and the user's local dates/hours (IANA timezone IDs).</summary>
public static class UserTime
{
    public const string DefaultTimezone = "Asia/Kolkata";

    public static DateOnly Today(TimeZoneInfo zone, TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);

    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    public static short LocalHour(DateTimeOffset instant, TimeZoneInfo zone) =>
        (short)TimeZoneInfo.ConvertTime(instant, zone).Hour;

    /// <summary>A local date + time in <paramref name="zone"/>, as UTC.</summary>
    public static DateTimeOffset At(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>12:00 local time on <paramref name="date"/>, as UTC. Used when a past day is ticked without a time.</summary>
    public static DateTimeOffset Midday(DateOnly date, TimeZoneInfo zone) => At(date, new TimeOnly(12, 0), zone);

    public static TimeZoneInfo FindZone(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
            return zone;
        return TimeZoneInfo.FindSystemTimeZoneById(DefaultTimezone);
    }
}

/// <summary>"Is this habit due on that day?" and week boundaries (weeks run Monday–Sunday).</summary>
public static class ScheduleCalendar
{
    /// <summary>Monday-first order of the weekdays.</summary>
    public static IReadOnlyList<DayOfWeek> Week { get; } =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    ];

    /// <summary>0 = Monday … 6 = Sunday.</summary>
    public static int MondayIndex(DayOfWeek day) => ((int)day + 6) % 7;

    /// <summary>
    /// Daily: every day. SpecificDays: listed weekdays. TimesPerWeek: any day can count, so every day is a candidate
    /// (progress is measured per week instead).
    /// </summary>
    public static bool IsScheduledOn(HabitSchedule schedule, DateOnly date) => schedule.FrequencyType switch
    {
        FrequencyType.Daily => true,
        FrequencyType.SpecificDays => schedule.DaysOfWeek?.Contains(date.DayOfWeek) == true,
        FrequencyType.TimesPerWeek => true,
        _ => false,
    };

    /// <summary>Monday of the week that contains <paramref name="date"/>.</summary>
    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-MondayIndex(date.DayOfWeek));

    /// <summary>How many times per week the schedule asks for (Daily = 7).</summary>
    public static int PerWeek(HabitSchedule schedule) => schedule.FrequencyType switch
    {
        FrequencyType.Daily => 7,
        FrequencyType.SpecificDays => schedule.DaysOfWeek?.Distinct().Count() ?? 0,
        FrequencyType.TimesPerWeek => schedule.TimesPerWeek ?? 1,
        _ => 0,
    };
}
