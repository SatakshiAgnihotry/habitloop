using System.Text.Json;
using HabitLoop.AnalyticsService.Clients;
using HabitLoop.AnalyticsService.Contracts;
using HabitLoop.AnalyticsService.Storage;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;

namespace HabitLoop.AnalyticsService.Services;

/// <summary>Builds the API answers from the table. Personal data by userId (JWT); community data after a membership check.</summary>
public sealed class AnalyticsQueries(
    IAnalyticsStore store,
    IUserDirectory users,
    ICommunityDirectory communities,
    TimeProvider clock)
{
    public const int MaxCohortWeeks = 26;

    public async Task<SummaryDto> GetSummaryAsync(Guid userId, CancellationToken ct)
    {
        var today = await TodayAsync(userId, ct);
        var habits = (await LoadHabitsAsync(userId, Keys.HabitPrefix, ct))
            .Where(h => h.ArchivedOn is null && h.StartDate <= today)
            .ToList();

        var perHabit = habits.Select(h =>
        {
            var counts = StatsCalculator.Last30Days(h, today);
            return new HabitSummaryDto(h.HabitId, h.Name, h.Category,
                StatsCalculator.CurrentStreak(h, today), StatsCalculator.LongestStreak(h, today),
                counts.Pct, counts.Done, counts.Scheduled, StatsCalculator.LastDoneDate(h, today));
        }).ToList();

        var days = Enumerable.Range(0, StatsCalculator.WindowDays)
            .Select(i => today.AddDays(i - (StatsCalculator.WindowDays - 1)))
            .Select(d =>
            {
                var total = habits.Aggregate(new Counts(), (sum, h) => sum + StatsCalculator.Day(h, d, today));
                return new DayCountDto(d, total.Done, total.Scheduled);
            })
            .ToList();

        var overall = new Counts(perHabit.Sum(h => h.DoneLast30d), perHabit.Sum(h => h.ScheduledLast30d));
        return new SummaryDto(
            new OverallDto(habits.Count, overall.Pct, overall.Done, overall.Scheduled,
                perHabit.Count == 0 ? 0 : perHabit.Max(h => h.CurrentStreak)),
            perHabit,
            days);
    }

    public async Task<HabitStatsDto> GetHabitStatsAsync(Guid userId, Guid habitId, CancellationToken ct)
    {
        var habit = (await LoadHabitsAsync(userId, Keys.Habit(habitId), ct)).FirstOrDefault(h => h.HabitId == habitId)
                    ?? throw new NotFoundException("Habit not found.");
        var today = await TodayAsync(userId, ct);

        return new HabitStatsDto(habit.HabitId, habit.Name,
            StatsCalculator.CurrentStreak(habit, today),
            StatsCalculator.LongestStreak(habit, today),
            StatsCalculator.Last30Days(habit, today).Pct,
            StatsCalculator.Trend(habit, today).Select(t => new TrendPointDto(t.Date, t.State.ToString())).ToList(),
            StatsCalculator.ByHourOfDay(habit, today).Select(x => new HourCountDto(x.Hour, x.Done)).ToList(),
            StatsCalculator.ByWeekday(habit, today).Select(x => new WeekdayStatsDto(x.Day, x.Done, x.Missed, x.Pct)).ToList());
    }

    /// <summary>
    /// Challenge leaderboard in the active community. 403 if not a member; 404 if the challenge isn't in this
    /// community (or nobody has joined it yet, so Analytics has never heard of it).
    /// </summary>
    public async Task<LeaderboardDto> GetLeaderboardAsync(Guid userId, Guid communityId, Guid challengeId, CancellationToken ct)
    {
        await RequireMemberAsync(communityId, userId, ct);
        var items = await store.QueryAsync(Keys.Challenge(communityId, challengeId), string.Empty, ct);
        var meta = items.FirstOrDefault(i => i.Sk == Keys.Meta) ?? throw new NotFoundException("Challenge not found.");
        var start = Keys.ParseDate(meta.S("startDate")!);
        var end = Keys.ParseDate(meta.S("endDate")!);
        var targetDays = (int)(meta.N("targetDays") ?? 1);

        var doneDays = items
            .Where(i => i.Sk.Contains(Keys.DayMarker, StringComparison.Ordinal) && i.S("status") == nameof(LogStatus.Done))
            .Select(i => Keys.Parts(i.Sk))
            .Select(p => (UserId: Guid.Parse(p["USER"]), Date: Keys.ParseDate(p["DAY"])))
            .Where(x => x.Date >= start && x.Date <= end)
            .Distinct()
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.Count());

        var rows = items
            .Where(i => i.Sk.StartsWith(Keys.UserPrefix, StringComparison.Ordinal) && !i.Sk.Contains(Keys.DayMarker, StringComparison.Ordinal))
            .Select(i => (UserId: Guid.Parse(Keys.Parts(i.Sk)["USER"]), Name: i.S("displayName") ?? "Member"))
            .Select(u => (u.UserId, u.Name, Days: doneDays.GetValueOrDefault(u.UserId)))
            .OrderByDescending(u => u.Days).ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var entries = new List<LeaderboardEntryDto>();
        for (var i = 0; i < rows.Count; i++)
        {
            var rank = i > 0 && rows[i].Days == rows[i - 1].Days ? entries[i - 1].Rank : i + 1;
            var pct = StatsCalculator.Round(Math.Min(100.0, 100.0 * rows[i].Days / Math.Max(1, targetDays)));
            entries.Add(new LeaderboardEntryDto(rank, rows[i].UserId, rows[i].Name, rows[i].Days, pct, rows[i].UserId == userId));
        }
        return new LeaderboardDto(challengeId, communityId, meta.S("challengeName") ?? "", targetDays, entries);
    }

    /// <summary>Group trends: per week, how many members were active and how much they did, plus totals per category.</summary>
    public async Task<CohortsDto> GetCohortsAsync(Guid userId, Guid communityId, int weeks, CancellationToken ct)
    {
        if (weeks is < 1 or > MaxCohortWeeks)
            throw new ValidationException("Validation failed.", [$"weeks: must be 1 to {MaxCohortWeeks}."]);
        await RequireMemberAsync(communityId, userId, ct);

        var currentWeek = ScheduleCalendar.WeekStart(await TodayAsync(userId, ct));
        var firstWeek = currentWeek.AddDays(-7 * (weeks - 1));
        var logs = (await store.QueryAsync(Keys.Community(communityId), Keys.WeekPrefix, ct))
            .Where(i => i.S("status") == nameof(LogStatus.Done))
            .Select(i => (Parts: Keys.Parts(i.Sk), Category: i.S("category")))
            .Select(x => (Week: Keys.ParseDate(x.Parts["WEEK"]), UserId: Guid.Parse(x.Parts["USER"]), x.Category))
            .Where(x => x.Week >= firstWeek && x.Week <= currentWeek)
            .ToList();

        var weekRows = Enumerable.Range(0, weeks).Select(i => firstWeek.AddDays(7 * i)).Select(week =>
        {
            var inWeek = logs.Where(l => l.Week == week).ToList();
            var active = inWeek.Select(l => l.UserId).Distinct().Count();
            return new CohortWeekDto(week, active, inWeek.Count, active == 0 ? 0 : StatsCalculator.Round((double)inWeek.Count / active));
        }).ToList();

        var byCategory = logs
            .Where(l => Enum.TryParse<ActivityCategory>(l.Category, out _))
            .GroupBy(l => Enum.Parse<ActivityCategory>(l.Category!))
            .Select(g => new CategoryCountDto(g.Key, g.Count()))
            .OrderByDescending(c => c.TotalDone).ThenBy(c => c.Category)
            .ToList();

        return new CohortsDto(communityId, weekRows, byCategory);
    }

    private async Task RequireMemberAsync(Guid communityId, Guid userId, CancellationToken ct)
    {
        if (!await communities.IsMemberAsync(communityId, userId, ct))
            throw new ForbiddenException("You are not a member of this community.");
    }

    private async Task<DateOnly> TodayAsync(Guid userId, CancellationToken ct) =>
        UserTime.Today(await users.GetTimeZoneAsync(userId, ct), clock);

    /// <summary>Habit items + their day items. Habits Analytics only knows from logs (no habit.created) are skipped.</summary>
    private async Task<IReadOnlyList<HabitView>> LoadHabitsAsync(Guid userId, string skPrefix, CancellationToken ct)
    {
        var items = await store.QueryAsync(Keys.User(userId), skPrefix, ct);
        var days = items
            .Where(i => i.Sk.Contains(Keys.DayMarker, StringComparison.Ordinal))
            .Select(i => (Parts: Keys.Parts(i.Sk), Item: i))
            .GroupBy(x => Guid.Parse(x.Parts["HABIT"]))
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<DateOnly, DayEntry>)g.ToDictionary(
                x => Keys.ParseDate(x.Parts["DAY"]),
                x => new DayEntry(Enum.Parse<LogStatus>(x.Item.S("status")!), x.Item.N("localHour") is { } h ? (int)h : null)));

        return items
            .Where(i => !i.Sk.Contains(Keys.DayMarker, StringComparison.Ordinal) && i.S("startDate") is not null && i.S("schedule") is not null)
            .Select(i =>
            {
                var habitId = Guid.Parse(Keys.Parts(i.Sk)["HABIT"]);
                return new HabitView(
                    habitId,
                    i.S("name") ?? "Habit",
                    Enum.TryParse<ActivityCategory>(i.S("category"), out var category) ? category : ActivityCategory.Other,
                    JsonSerializer.Deserialize<HabitSchedule>(i.S("schedule")!, HabitLoopJson.Options)!,
                    Keys.ParseDate(i.S("startDate")!),
                    i.S("archivedOn") is { } archived ? Keys.ParseDate(archived) : null,
                    days.GetValueOrDefault(habitId) ?? new Dictionary<DateOnly, DayEntry>());
            })
            .ToList();
    }
}
