using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;

namespace HabitLoop.AnalyticsService.Services;

/// <summary>What Analytics knows about one habit: the copy from habit.* events plus one entry per logged day.</summary>
public sealed record HabitView(
    Guid HabitId,
    string Name,
    ActivityCategory Category,
    HabitSchedule Schedule,
    DateOnly StartDate,
    DateOnly? ArchivedOn,
    IReadOnlyDictionary<DateOnly, DayEntry> Days);

public sealed record DayEntry(LogStatus Status, int? LocalHour);

/// <summary>How one day looks for a habit.</summary>
public enum DayState
{
    /// <summary>Before the start date, after archiving, or in the future.</summary>
    OutOfRange,
    NotScheduled,
    Done,
    Missed,

    /// <summary>Today, scheduled, not logged yet: not counted as Missed until the day is over.</summary>
    Pending,
}

/// <summary>Done and scheduled counts over a period.</summary>
public readonly record struct Counts(int Done, int Scheduled)
{
    public static Counts operator +(Counts a, Counts b) => new(a.Done + b.Done, a.Scheduled + b.Scheduled);
    public double Pct => Scheduled == 0 ? 0 : StatsCalculator.Round(100.0 * Done / Scheduled);
}

/// <summary>
/// The analytics rules (docs/contracts/api.md §5), as pure functions so they're easy to test:
/// <list type="bullet">
/// <item>Missed = an explicit Missed log, or a scheduled past day with no log. Today isn't Missed until it's over.</item>
/// <item>Daily/SpecificDays streak = consecutive scheduled days that are Done, counting back from today
///   (today counts only if already Done).</item>
/// <item>TimesPerWeek streak = consecutive weeks (Monday–Sunday) that hit the target; the current week counts only
///   once it's met. The first week's target is cut down if the habit started mid-week.</item>
/// </list>
/// Limitation (documented): the habit's current schedule is used for its whole history.
/// </summary>
public static class StatsCalculator
{
    public const int WindowDays = 30;

    public static double Round(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

    private static bool IsWeekly(HabitView h) => h.Schedule.FrequencyType == FrequencyType.TimesPerWeek;

    /// <summary>The last day that counts: today, or the archive date if earlier.</summary>
    public static DateOnly LastDay(HabitView h, DateOnly today) => h.ArchivedOn is { } a && a < today ? a : today;

    public static DayState State(HabitView h, DateOnly date, DateOnly today)
    {
        if (date < h.StartDate || date > LastDay(h, today))
            return DayState.OutOfRange;
        if (h.Days.TryGetValue(date, out var entry))
            return entry.Status == LogStatus.Done ? DayState.Done : DayState.Missed;
        if (IsWeekly(h) || !ScheduleCalendar.IsScheduledOn(h.Schedule, date))
            return DayState.NotScheduled;   // TimesPerWeek has no fixed days: only explicit logs count per day
        return date < today ? DayState.Missed : DayState.Pending;
    }

    /// <summary>Done vs scheduled between <paramref name="from"/> and <paramref name="to"/> (inclusive).</summary>
    public static Counts CountsBetween(HabitView h, DateOnly from, DateOnly to, DateOnly today)
    {
        from = Max(from, h.StartDate);
        to = Min(to, LastDay(h, today));
        if (from > to)
            return default;
        return IsWeekly(h) ? WeeklyCounts(h, from, to, today) : DailyCounts(h, from, to, today);
    }

    public static Counts Last30Days(HabitView h, DateOnly today) =>
        CountsBetween(h, today.AddDays(-(WindowDays - 1)), today, today);

    private static Counts DailyCounts(HabitView h, DateOnly from, DateOnly to, DateOnly today)
    {
        var done = 0;
        var scheduled = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (!ScheduleCalendar.IsScheduledOn(h.Schedule, d))
                continue;   // a Done on an unscheduled day shows in the trend but doesn't change completion
            switch (State(h, d, today))
            {
                case DayState.Done: done++; scheduled++; break;
                case DayState.Missed: scheduled++; break;
            }
        }
        return new Counts(done, scheduled);
    }

    /// <summary>
    /// Per week in the range: expected = the week's target, cut to the days of that week inside the range.
    /// The current week is never "behind": its expected count is at most what's already done.
    /// </summary>
    private static Counts WeeklyCounts(HabitView h, DateOnly from, DateOnly to, DateOnly today)
    {
        var total = new Counts();
        for (var week = ScheduleCalendar.WeekStart(from); week <= to; week = week.AddDays(7))
        {
            var start = Max(week, from);
            var end = Min(week.AddDays(6), to);
            var daysInRange = end.DayNumber - start.DayNumber + 1;
            var done = DoneBetween(h, start, end, today);
            var expected = Math.Min(WeekTarget(h, week), daysInRange);
            if (!IsWeekComplete(h, week, today))
                expected = Math.Min(expected, done);
            total += new Counts(Math.Min(done, expected), expected);
        }
        return total;
    }

    /// <summary>The week's target: timesPerWeek, or fewer if the habit started during that week.</summary>
    public static int WeekTarget(HabitView h, DateOnly weekStart)
    {
        var target = h.Schedule.TimesPerWeek ?? 1;
        var firstDay = Max(weekStart, h.StartDate);
        var daysAvailable = weekStart.AddDays(6).DayNumber - firstDay.DayNumber + 1;
        return Math.Clamp(Math.Min(target, daysAvailable), 0, 7);
    }

    private static bool IsWeekComplete(HabitView h, DateOnly weekStart, DateOnly today) =>
        weekStart.AddDays(6) < today || (h.ArchivedOn is { } a && weekStart.AddDays(6) >= a && a < today);

    private static int DoneBetween(HabitView h, DateOnly from, DateOnly to, DateOnly today)
    {
        var done = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
            if (State(h, d, today) == DayState.Done)
                done++;
        return done;
    }

    public static int CurrentStreak(HabitView h, DateOnly today) =>
        IsWeekly(h) ? CurrentWeeklyStreak(h, today) : CurrentDailyStreak(h, today);

    public static int LongestStreak(HabitView h, DateOnly today) =>
        IsWeekly(h) ? LongestWeeklyStreak(h, today) : LongestDailyStreak(h, today);

    private static int CurrentDailyStreak(HabitView h, DateOnly today)
    {
        var streak = 0;
        for (var d = LastDay(h, today); d >= h.StartDate; d = d.AddDays(-1))
        {
            if (!ScheduleCalendar.IsScheduledOn(h.Schedule, d))
                continue;
            var state = State(h, d, today);
            if (state == DayState.Done)
                streak++;
            else if (state != DayState.Pending)
                break;
        }
        return streak;
    }

    private static int LongestDailyStreak(HabitView h, DateOnly today)
    {
        int best = 0, run = 0;
        for (var d = h.StartDate; d <= LastDay(h, today); d = d.AddDays(1))
        {
            if (!ScheduleCalendar.IsScheduledOn(h.Schedule, d))
                continue;
            switch (State(h, d, today))
            {
                case DayState.Done: best = Math.Max(best, ++run); break;
                case DayState.Missed: run = 0; break;
            }
        }
        return best;
    }

    /// <summary>Each week from the habit's first week to the last: (met target?, complete?).</summary>
    private static List<(bool Met, bool Complete)> Weeks(HabitView h, DateOnly today)
    {
        var weeks = new List<(bool, bool)>();
        var last = LastDay(h, today);
        for (var week = ScheduleCalendar.WeekStart(h.StartDate); week <= last; week = week.AddDays(7))
        {
            var done = DoneBetween(h, Max(week, h.StartDate), Min(week.AddDays(6), last), today);
            weeks.Add((done >= Math.Max(1, WeekTarget(h, week)), IsWeekComplete(h, week, today)));
        }
        return weeks;
    }

    private static int CurrentWeeklyStreak(HabitView h, DateOnly today)
    {
        var streak = 0;
        var weeks = Weeks(h, today);
        for (var i = weeks.Count - 1; i >= 0; i--)
        {
            if (weeks[i].Met)
                streak++;
            else if (weeks[i].Complete)
                break;
        }
        return streak;
    }

    private static int LongestWeeklyStreak(HabitView h, DateOnly today)
    {
        int best = 0, run = 0;
        foreach (var (met, complete) in Weeks(h, today))
        {
            if (met)
                best = Math.Max(best, ++run);
            else if (complete)
                run = 0;
        }
        return best;
    }

    public static DateOnly? LastDoneDate(HabitView h, DateOnly today) =>
        h.Days.Where(d => d.Value.Status == LogStatus.Done && State(h, d.Key, today) == DayState.Done)
            .Select(d => (DateOnly?)d.Key).Max();

    /// <summary>Last 30 days, oldest first. Today is left out until it's logged.</summary>
    public static IReadOnlyList<(DateOnly Date, DayState State)> Trend(HabitView h, DateOnly today)
    {
        var trend = new List<(DateOnly, DayState)>();
        for (var d = today.AddDays(-(WindowDays - 1)); d <= today; d = d.AddDays(1))
        {
            var state = State(h, d, today);
            if (state == DayState.Pending)
                continue;
            trend.Add((d, state == DayState.OutOfRange ? DayState.NotScheduled : state));
        }
        return trend;
    }

    /// <summary>Done logs per hour of day (only real times; past-day ticks without a time have no hour).</summary>
    public static IReadOnlyList<(int Hour, int Done)> ByHourOfDay(HabitView h, DateOnly today) =>
        h.Days.Where(d => d.Value is { Status: LogStatus.Done, LocalHour: not null } && State(h, d.Key, today) == DayState.Done)
            .GroupBy(d => d.Value.LocalHour!.Value)
            .OrderBy(g => g.Key)
            .Select(g => (g.Key, g.Count()))
            .ToList();

    /// <summary>Done and Missed per weekday over the whole history (Monday first, only weekdays with data).</summary>
    public static IReadOnlyList<(DayOfWeek Day, int Done, int Missed, double Pct)> ByWeekday(HabitView h, DateOnly today)
    {
        var done = new int[7];
        var missed = new int[7];
        for (var d = h.StartDate; d <= LastDay(h, today); d = d.AddDays(1))
        {
            var index = ScheduleCalendar.MondayIndex(d.DayOfWeek);
            switch (State(h, d, today))
            {
                case DayState.Done: done[index]++; break;
                case DayState.Missed: missed[index]++; break;
            }
        }
        return ScheduleCalendar.Week
            .Select((day, i) => (day, done[i], missed[i], done[i] + missed[i] == 0 ? 0 : Round(100.0 * done[i] / (done[i] + missed[i]))))
            .Where(x => x.Item2 + x.Item3 > 0)
            .ToList();
    }

    /// <summary>
    /// One day for the 30-day chart: Done count and "scheduled" count (for TimesPerWeek only logged days count,
    /// because it has no fixed days).
    /// </summary>
    public static Counts Day(HabitView h, DateOnly date, DateOnly today)
    {
        if (!IsWeekly(h) && !ScheduleCalendar.IsScheduledOn(h.Schedule, date))
            return default;
        return State(h, date, today) switch
        {
            DayState.Done => new Counts(1, 1),
            DayState.Missed => new Counts(0, 1),
            _ => default,
        };
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
}
