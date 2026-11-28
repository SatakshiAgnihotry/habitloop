using System.Globalization;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;

namespace HabitLoop.RecommendationService.Services;

public sealed record HabitInput(Guid Id, string Name, ActivityCategory Category, HabitSchedule Schedule, DateOnly StartDate);

public sealed record LogInput(Guid HabitId, DateOnly Date, LogStatus Status, int? LocalHour);

public sealed record ChallengeOption(Guid Id, Guid CommunityId, string Name, ActivityCategory Category, DateOnly StartDate,
    DateOnly EndDate, int ParticipantCount);

public sealed record CommunityOption(Guid Id, string Name, ActivityCategory? Category, int MemberCount);

public sealed record RuleInput(
    DateOnly Today,
    IReadOnlyList<HabitInput> Habits,
    IReadOnlyList<LogInput> Logs,
    IReadOnlyCollection<ActivityCategory> Interests,
    IReadOnlyList<ChallengeOption> Challenges,
    IReadOnlyList<CommunityOption> Communities);

/// <summary>
/// One suggestion the rules came up with. <see cref="Schedule"/> is the full new schedule (schedule types only).
/// <see cref="IsStarter"/>: a tip for a new habit (no history yet); it isn't offered again once the user accepted it.
/// </summary>
public sealed record Candidate(
    RecommendationType Type,
    Guid? HabitId,
    string? HabitName,
    Guid? ChallengeId,
    Guid? CommunityId,
    string Title,
    string Reason,
    HabitSchedule? Schedule,
    bool IsStarter = false)
{
    public (RecommendationType, Guid?, Guid?, Guid?) Key => (Type, HabitId, ChallengeId, CommunityId);
}

public static class RecommendationRules
{
    public const int TimingLookbackDays = 56;
    public const int TimingMaxLogs = 20;
    public const int TimingMinLogs = 8;
    public const double TimingMinShare = 0.6;
    public const double TimingMinLead = 0.3;

    public const int FrequencyPeriodDays = 21;
    public const int FrequencyMinDays = 14;
    public const int FrequencyMinScheduled = 6;
    public const double FrequencyLowRate = 0.5;
    public const double FrequencyHighRate = 0.9;

    public const int WeekdayPeriodDays = 42;
    public const int WeekdayMinOccurrences = 3;
    public const double WeekdayMinMissedShare = 2.0 / 3;
    public const double WeekdayMinOtherRate = 0.6;

    public const int MaxChallengeSuggestions = 3;
    public const int MaxCommunitySuggestions = 2;

    public static IReadOnlyList<Candidate> Evaluate(RuleInput input)
    {
        var results = new List<Candidate>();
        var logsByHabit = input.Logs.ToLookup(l => l.HabitId);
        foreach (var habit in input.Habits)
        {
            var logs = logsByHabit[habit.Id].Where(l => l.Date >= habit.StartDate && l.Date <= input.Today)
                .GroupBy(l => l.Date).ToDictionary(g => g.Key, g => g.First());
            var isNew = IsNewHabit(habit, logs, input.Today);
            AddIfAny(results, Timing(habit, logs, input.Today) ?? (isNew ? StarterTiming(habit) : null));
            AddIfAny(results, Frequency(habit, logs, input.Today) ?? (isNew ? StarterFrequency(habit) : null));
            AddIfAny(results, WeakWeekday(habit, logs, input.Today));
        }
        results.AddRange(Interests(input));
        return results;
    }

    private static void AddIfAny(List<Candidate> list, Candidate? candidate)
    {
        if (candidate is not null)
            list.Add(candidate);
    }

    /// <summary>
    /// Looks at the last (up to) 20 Done logs with a real time in the last 8 weeks. If at least 8 exist and one
    /// 2-hour window holds ≥ 60% of them, while the planned time's window holds at least 30 points fewer, suggest
    /// the busiest hour in that window. Also fires when no time is planned yet.
    /// </summary>
    public static Candidate? Timing(HabitInput habit, IReadOnlyDictionary<DateOnly, LogInput> logs, DateOnly today)
    {
        var hours = logs.Values
            .Where(l => l is { Status: LogStatus.Done, LocalHour: not null } && l.Date >= today.AddDays(-(TimingLookbackDays - 1)))
            .OrderByDescending(l => l.Date)
            .Take(TimingMaxLogs)
            .Select(l => l.LocalHour!.Value)
            .ToList();
        if (hours.Count < TimingMinLogs)
            return null;

        int InWindow(int start) => hours.Count(h => h == start || h == start + 1);
        var bestStart = Enumerable.Range(0, 23).OrderByDescending(InWindow).ThenBy(h => h).First();
        var best = InWindow(bestStart);
        var share = (double)best / hours.Count;
        if (share < TimingMinShare)
            return null;

        var preferred = habit.Schedule.PreferredTime;
        if (preferred is { } planned)
        {
            var plannedHour = planned.Hour;
            if (plannedHour == bestStart || plannedHour == bestStart + 1)
                return null;   // the plan already matches what the user does
            var plannedShare = (double)InWindow(plannedHour) / hours.Count;
            if (share - plannedShare < TimingMinLead)
                return null;
        }

        var suggestedHour = new[] { bestStart, bestStart + 1 }.OrderByDescending(h => hours.Count(x => x == h)).ThenBy(h => h).First();
        var suggested = new TimeOnly(suggestedHour, 0);
        var title = preferred is null ? $"Plan {habit.Name} for {Time(suggested)}?" : $"Move {habit.Name} to {Time(suggested)}?";
        var reason = $"{best} of your last {hours.Count} {habit.Name} logs were done between {Time(new TimeOnly(bestStart, 0))} and " +
                     $"{Time(new TimeOnly((bestStart + 2) % 24, 0))}" +
                     (preferred is { } p ? $", but it's planned for {Time(p)}." : ", and it has no planned time yet.");
        return new Candidate(RecommendationType.Timing, habit.Id, habit.Name, null, null, title, reason,
            habit.Schedule with { PreferredTime = suggested });
    }

    /// <summary>
    /// Last 3 full weeks (before today, from the start date; the habit must be ≥ 14 days old with ≥ 6 planned
    /// times). Under 50% → fewer times per week (about what the user really does). Over 90% → one more.
    /// </summary>
    public static Candidate? Frequency(HabitInput habit, IReadOnlyDictionary<DateOnly, LogInput> logs, DateOnly today)
    {
        var (from, to) = Period(habit, today, FrequencyPeriodDays);
        var days = to.DayNumber - from.DayNumber + 1;
        if (days < FrequencyMinDays)
            return null;

        var schedule = habit.Schedule;
        var perWeek = ScheduleCalendar.PerWeek(schedule);
        int done, scheduled;
        if (schedule.FrequencyType == FrequencyType.TimesPerWeek)
        {
            done = Dates(from, to).Count(d => IsDone(logs, d));
            scheduled = (int)Math.Round(perWeek * days / 7.0, MidpointRounding.AwayFromZero);
        }
        else
        {
            var planned = Dates(from, to).Where(d => ScheduleCalendar.IsScheduledOn(schedule, d)).ToList();
            scheduled = planned.Count;
            done = planned.Count(d => IsDone(logs, d));
        }
        if (scheduled < FrequencyMinScheduled)
            return null;

        var rate = (double)done / scheduled;
        var stats = $"You did it {done} of {scheduled} planned times in the last 3 weeks ({Pct(rate)}%).";

        if (rate < FrequencyLowRate && perWeek > 1)
        {
            var actualPerWeek = done / (days / 7.0);
            var target = Math.Clamp((int)Math.Round(actualPerWeek, MidpointRounding.AwayFromZero), 1, perWeek - 1);
            var newSchedule = schedule.FrequencyType == FrequencyType.SpecificDays
                ? schedule with { DaysOfWeek = StrongestDays(schedule, logs, from, to, target) }
                : schedule with { FrequencyType = FrequencyType.TimesPerWeek, DaysOfWeek = null, TimesPerWeek = target };
            var unit = schedule.FrequencyType == FrequencyType.SpecificDays ? "days" : "times";
            var keep = schedule.FrequencyType == FrequencyType.SpecificDays
                ? $" Keep your best days: {string.Join(", ", newSchedule.DaysOfWeek!)}."
                : "";
            return new Candidate(RecommendationType.Frequency, habit.Id, habit.Name, null, null,
                $"Lower {habit.Name} to {target} {Plural(target, unit)} a week?",
                $"{stats} A lighter goal is easier to keep.{keep}", newSchedule);
        }

        if (rate > FrequencyHighRate && perWeek < 7 && schedule.FrequencyType != FrequencyType.Daily)
        {
            HabitSchedule newSchedule;
            string extra;
            if (schedule.FrequencyType == FrequencyType.TimesPerWeek)
            {
                var target = perWeek + 1;
                newSchedule = target >= 7
                    ? schedule with { FrequencyType = FrequencyType.Daily, TimesPerWeek = null, DaysOfWeek = null }
                    : schedule with { TimesPerWeek = target };
                extra = "";
            }
            else
            {
                var added = BestUnscheduledDay(schedule, logs, from, to, after: null);
                newSchedule = schedule with { DaysOfWeek = OrderDays(schedule.DaysOfWeek!.Append(added)) };
                extra = $" Add {added}?";
            }
            var newPerWeek = ScheduleCalendar.PerWeek(newSchedule);
            var unit = schedule.FrequencyType == FrequencyType.SpecificDays ? "days" : "times";
            return new Candidate(RecommendationType.Frequency, habit.Id, habit.Name, null, null,
                newPerWeek >= 7 ? $"Make {habit.Name} daily?" : $"Raise {habit.Name} to {newPerWeek} {Plural(newPerWeek, unit)} a week?",
                $"{stats} Ready for one more?{extra}", newSchedule);
        }
        return null;
    }

    /// <summary>
    /// Last 6 weeks (Daily and SpecificDays). A planned weekday seen ≥ 3 times and missed ≥ 2/3 of the time, while
    /// the other planned days are ≥ 60% done, is swapped for the strongest unplanned day (SpecificDays) or dropped (Daily).
    /// </summary>
    public static Candidate? WeakWeekday(HabitInput habit, IReadOnlyDictionary<DateOnly, LogInput> logs, DateOnly today)
    {
        var schedule = habit.Schedule;
        if (schedule.FrequencyType == FrequencyType.TimesPerWeek)
            return null;

        var (from, to) = Period(habit, today, WeekdayPeriodDays);
        var planned = Dates(from, to).Where(d => ScheduleCalendar.IsScheduledOn(schedule, d)).ToList();
        var weak = planned
            .GroupBy(d => d.DayOfWeek)
            .Select(g => (Day: g.Key, Occurrences: g.Count(), Missed: g.Count(d => !IsDone(logs, d))))
            .Where(x => x.Occurrences >= WeekdayMinOccurrences && (double)x.Missed / x.Occurrences >= WeekdayMinMissedShare)
            .OrderByDescending(x => (double)x.Missed / x.Occurrences).ThenByDescending(x => x.Occurrences)
            .ThenBy(x => ScheduleCalendar.MondayIndex(x.Day))
            .Cast<(DayOfWeek Day, int Occurrences, int Missed)?>()
            .FirstOrDefault();
        if (weak is not { } w)
            return null;

        var others = planned.Where(d => d.DayOfWeek != w.Day).ToList();
        if (others.Count == 0)
            return null;
        var otherRate = (double)others.Count(d => IsDone(logs, d)) / others.Count;
        if (otherRate < WeekdayMinOtherRate)
            return null;

        var stats = $"You missed {w.Missed} of the last {w.Occurrences} {w.Day}s, but did {Pct(otherRate)}% of your other planned days.";
        var current = schedule.FrequencyType == FrequencyType.Daily ? ScheduleCalendar.Week : schedule.DaysOfWeek!;
        if (current.Count >= 7)
        {
            var newSchedule = schedule with
            {
                FrequencyType = FrequencyType.SpecificDays, TimesPerWeek = null,
                DaysOfWeek = ScheduleCalendar.Week.Where(d => d != w.Day).ToList(),
            };
            return new Candidate(RecommendationType.WeakWeekday, habit.Id, habit.Name, null, null,
                $"Skip {w.Day}s for {habit.Name}?", $"{stats} A day off keeps the rest of the week on track.", newSchedule);
        }

        var replacement = BestUnscheduledDay(schedule, logs, from, to, after: w.Day);
        var swapped = schedule with { DaysOfWeek = OrderDays(current.Where(d => d != w.Day).Append(replacement)) };
        return new Candidate(RecommendationType.WeakWeekday, habit.Id, habit.Name, null, null,
            $"Swap {w.Day} for {replacement} for {habit.Name}?", stats, swapped);
    }

    /// <summary>
    /// "New" = younger than <see cref="FrequencyMinDays"/> days and fewer than <see cref="TimingMinLogs"/> Done logs:
    /// exactly when the Timing and Frequency statistics can't say anything yet.
    /// </summary>
    public static bool IsNewHabit(HabitInput habit, IReadOnlyDictionary<DateOnly, LogInput> logs, DateOnly today) =>
        today.DayNumber - habit.StartDate.DayNumber < FrequencyMinDays
        && logs.Values.Count(l => l.Status == LogStatus.Done) < TimingMinLogs;

    /// <summary>Two typical times per category: (first, second). A run: morning 07:00 or evening 18:00.</summary>
    public static (TimeOnly First, TimeOnly Second) StarterTimes(ActivityCategory category) => category switch
    {
        ActivityCategory.Running or ActivityCategory.Walking or ActivityCategory.Cycling or ActivityCategory.Swimming
            or ActivityCategory.Workout => (new TimeOnly(7, 0), new TimeOnly(18, 0)),
        ActivityCategory.Yoga or ActivityCategory.Meditation => (new TimeOnly(7, 0), new TimeOnly(20, 0)),
        ActivityCategory.Reading or ActivityCategory.Learning => (new TimeOnly(8, 0), new TimeOnly(21, 0)),
        ActivityCategory.Hydration or ActivityCategory.Nutrition => (new TimeOnly(9, 0), new TimeOnly(13, 0)),
        ActivityCategory.Sleep => (new TimeOnly(22, 0), new TimeOnly(23, 0)),
        _ => (new TimeOnly(8, 0), new TimeOnly(19, 0)),
    };

    /// <summary>
    /// New habit: offer the other typical time of day (planned in the morning → try the evening, and the other way
    /// round; no time yet → the first one), so the user can find the time that suits them.
    /// </summary>
    public static Candidate StarterTiming(HabitInput habit)
    {
        var (first, second) = StarterTimes(habit.Category);
        var planned = habit.Schedule.PreferredTime;
        TimeOnly suggested;
        if (planned is not { } p)
            suggested = first;
        else
        {
            static int Distance(TimeOnly a, TimeOnly b)
            {
                var minutes = Math.Abs(a.Hour * 60 + a.Minute - (b.Hour * 60 + b.Minute));
                return Math.Min(minutes, 24 * 60 - minutes);
            }
            suggested = Distance(p, first) <= Distance(p, second) ? second : first;
        }

        var part = PartOfDay(suggested);
        var title = planned is null
            ? $"Plan {habit.Name} for the {part} ({Time(suggested)})?"
            : $"Try {habit.Name} in the {part} ({Time(suggested)})?";
        var reason = planned is { } at
            ? $"Starter tip: {habit.Name} is new and planned for {Time(at)}. Try the {part} for a week to see which time " +
              "suits you better; you can move it back any time."
            : $"Starter tip: {habit.Name} is new and has no planned time yet. A fixed time makes a new habit easier to keep.";
        return new Candidate(RecommendationType.Timing, habit.Id, habit.Name, null, null, title, reason,
            habit.Schedule with { PreferredTime = suggested }, IsStarter: true);
    }

    /// <summary>
    /// New habit: Daily or 4+ a week → start with 3 times a week; 1-3 fixed days → the same number, any days
    /// (easier to catch up); 1-3 times a week → fixed, spread-out days (easier to remember).
    /// </summary>
    public static Candidate StarterFrequency(HabitInput habit)
    {
        var schedule = habit.Schedule;
        var perWeek = ScheduleCalendar.PerWeek(schedule);
        HabitSchedule proposed;
        string title, reason;
        if (perWeek >= 4)
        {
            proposed = schedule with { FrequencyType = FrequencyType.TimesPerWeek, DaysOfWeek = null, TimesPerWeek = 3 };
            title = $"Start {habit.Name} with 3 times a week?";
            reason = $"Starter tip: {habit.Name} is new and planned {(perWeek >= 7 ? "every day" : $"{perWeek} days a week")}. " +
                     "Starting smaller makes it easier to keep going; you can raise it later.";
        }
        else if (schedule.FrequencyType == FrequencyType.SpecificDays)
        {
            proposed = schedule with { FrequencyType = FrequencyType.TimesPerWeek, DaysOfWeek = null, TimesPerWeek = perWeek };
            title = $"Make {habit.Name} {perWeek} {Plural(perWeek, "times")} a week, any days?";
            reason = $"Starter tip: {habit.Name} is new and fixed to {string.Join(", ", schedule.DaysOfWeek!)}. " +
                     "With a weekly count you can still catch up when a planned day doesn't work out.";
        }
        else
        {
            List<DayOfWeek> days = perWeek switch
            {
                1 => [DayOfWeek.Saturday],
                2 => [DayOfWeek.Tuesday, DayOfWeek.Saturday],
                _ => [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday],
            };
            proposed = schedule with { FrequencyType = FrequencyType.SpecificDays, TimesPerWeek = null, DaysOfWeek = days };
            title = $"Fix {habit.Name} to {string.Join(", ", days.Select(d => d.ToString()[..3]))}?";
            reason = $"Starter tip: {habit.Name} is new and planned {perWeek} {Plural(perWeek, "times")} a week. " +
                     "Fixed, spread-out days are easier to remember while it becomes a routine.";
        }
        return new Candidate(RecommendationType.Frequency, habit.Id, habit.Name, null, null, title, reason, proposed,
            IsStarter: true);
    }

    private static string PartOfDay(TimeOnly t) => t.Hour switch
    {
        < 12 => "morning",
        < 17 => "afternoon",
        < 21 => "evening",
        _ => "night",
    };

    /// <summary>
    /// Public challenges (in the user's communities) and public communities whose category matches an interest or a
    /// habit. The Challenge Service already leaves out what the user has joined.
    /// </summary>
    public static IEnumerable<Candidate> Interests(RuleInput input)
    {
        var habitCategories = input.Habits.Select(h => h.Category).ToHashSet();
        string Why(ActivityCategory category) => input.Interests.Contains(category)
            ? $"you listed {category} as an interest"
            : $"you have a {category} habit";
        bool Matches(ActivityCategory? c) => c is { } category && (input.Interests.Contains(category) || habitCategories.Contains(category));

        foreach (var c in input.Challenges.Where(c => Matches(c.Category) && c.EndDate >= input.Today)
                     .OrderBy(c => c.StartDate).ThenBy(c => c.Name).Take(MaxChallengeSuggestions))
        {
            var when = c.StartDate > input.Today ? $"starts {Day(c.StartDate)}" : $"runs until {Day(c.EndDate)}";
            yield return new Candidate(RecommendationType.Challenge, null, null, c.Id, c.CommunityId,
                $"Join the \"{c.Name}\" challenge?",
                $"It's a {c.Category} challenge in your community that {when} ({c.ParticipantCount} joined so far), and {Why(c.Category)}.",
                null);
        }

        foreach (var c in input.Communities.Where(c => Matches(c.Category))
                     .OrderByDescending(c => c.MemberCount).ThenBy(c => c.Name).Take(MaxCommunitySuggestions))
        {
            yield return new Candidate(RecommendationType.Community, null, null, null, c.Id,
                $"Join the \"{c.Name}\" community?",
                $"A public {c.Category} community with {c.MemberCount} {Plural(c.MemberCount, "members")}, and {Why(c.Category!.Value)}.",
                null);
        }
    }

    /// <summary>The last <paramref name="days"/> days before today, not before the habit's start.</summary>
    private static (DateOnly From, DateOnly To) Period(HabitInput habit, DateOnly today, int days)
    {
        var to = today.AddDays(-1);
        var from = today.AddDays(-days);
        return (from < habit.StartDate ? habit.StartDate : from, to);
    }

    private static IEnumerable<DateOnly> Dates(DateOnly from, DateOnly to)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
            yield return d;
    }

    private static bool IsDone(IReadOnlyDictionary<DateOnly, LogInput> logs, DateOnly date) =>
        logs.TryGetValue(date, out var log) && log.Status == LogStatus.Done;

    /// <summary>The <paramref name="count"/> planned weekdays with the best completion (Monday order on ties).</summary>
    private static List<DayOfWeek> StrongestDays(HabitSchedule schedule, IReadOnlyDictionary<DateOnly, LogInput> logs,
        DateOnly from, DateOnly to, int count) =>
        OrderDays(schedule.DaysOfWeek!
            .Select(day =>
            {
                var dates = Dates(from, to).Where(d => d.DayOfWeek == day).ToList();
                return (Day: day, Rate: dates.Count == 0 ? 0 : (double)dates.Count(d => IsDone(logs, d)) / dates.Count);
            })
            .OrderByDescending(x => x.Rate).ThenBy(x => ScheduleCalendar.MondayIndex(x.Day))
            .Take(count)
            .Select(x => x.Day));

    /// <summary>
    /// An unplanned weekday: the one with the most Done logs anyway (extra effort), otherwise the next free day
    /// after <paramref name="after"/> (or the first free day).
    /// </summary>
    private static DayOfWeek BestUnscheduledDay(HabitSchedule schedule, IReadOnlyDictionary<DateOnly, LogInput> logs,
        DateOnly from, DateOnly to, DayOfWeek? after)
    {
        var planned = schedule.DaysOfWeek ?? [];
        var start = after is { } a ? ScheduleCalendar.MondayIndex(a) + 1 : 0;
        return ScheduleCalendar.Week
            .Where(d => !planned.Contains(d) && d != after)
            .OrderByDescending(d => Dates(from, to).Count(x => x.DayOfWeek == d && IsDone(logs, x)))
            .ThenBy(d => (ScheduleCalendar.MondayIndex(d) - start + 7) % 7)
            .First();
    }

    private static List<DayOfWeek> OrderDays(IEnumerable<DayOfWeek> days) =>
        days.Distinct().OrderBy(ScheduleCalendar.MondayIndex).ToList();

    private static string Time(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
    private static string Day(DateOnly d) => d.ToString("d MMM", CultureInfo.InvariantCulture);
    private static int Pct(double rate) => (int)Math.Round(rate * 100, MidpointRounding.AwayFromZero);
    private static string Plural(int n, string unit) => n == 1 ? unit.TrimEnd('s') : unit;
}
