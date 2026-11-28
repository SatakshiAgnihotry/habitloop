using HabitLoop.ActivityService.Clients;
using HabitLoop.ActivityService.Contracts;
using HabitLoop.ActivityService.Data;
using HabitLoop.ActivityService.Domain;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.ActivityService.Services;

/// <summary>Done/Missed logs and the "Today" screen.</summary>
public sealed class LogsService(
    ActivityDbContext db,
    HabitsService habits,
    IUserDirectory users,
    IEventBus events,
    EventFactory eventFactory,
    TimeProvider clock,
    ILogger<LogsService> logger)
{
    private const int DefaultRangeDays = 30;
    private const int MaxRangeDays = 366;

    /// <summary>Creates the log for that date (created = true) or changes its status (created = false).</summary>
    public async Task<(ActivityLogDto Log, bool Created)> LogAsync(Guid userId, Guid habitId, LogRequest request, CancellationToken ct)
    {
        var habit = await habits.FindAsync(userId, habitId, tracking: false, ct);
        if (habit.IsArchived)
            throw new ValidationException("This habit is archived and can't be logged.");

        var zone = await users.GetTimeZoneAsync(userId, ct);
        var today = UserTime.Today(zone, clock);
        var date = request.Date!.Value;
        var status = request.Status!.Value;
        if (date > today)
            throw new ValidationException("Validation failed.", ["date: can't be in the future."]);
        if (date < habit.StartDate)
            throw new ValidationException("Validation failed.", [$"date: can't be before the habit started ({habit.StartDate:yyyy-MM-dd})."]);

        var (completedAt, localHour) = CompletionTime(status, request.CompletedAt, date, today, zone);
        var now = clock.GetUtcNow();
        var log = await db.Logs.FirstOrDefaultAsync(l => l.HabitId == habitId && l.LogDate == date, ct);
        LogStatus? previousStatus = null;
        var created = log is null;

        if (log is null)
        {
            log = new ActivityLog
            {
                HabitId = habitId, UserId = userId, LogDate = date, Status = status, Source = LogSource.Manual,
                CompletedAt = completedAt, LocalHour = localHour, CreatedAt = now, UpdatedAt = now,
            };
            db.Logs.Add(log);
        }
        else if (log.Status == status)
        {
            if (status == LogStatus.Done && request.CompletedAt is not null)
            {
                log.CompletedAt = completedAt;
                log.LocalHour = localHour;
                log.UpdatedAt = now;
                await db.SaveChangesAsync(ct);
            }
            return (ToDto(log), false);
        }
        else
        {
            previousStatus = log.Status;
            log.Status = status;
            log.Source = LogSource.Manual;
            log.CompletedAt = completedAt;
            log.LocalHour = localHour;
            log.UpdatedAt = now;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("This day was logged at the same moment by another request. Please retry.");
        }

        logger.LogInformation("ActivityLogged {LogId} {HabitId} {Date} {Status} (previous {PreviousStatus})",
            log.Id, habitId, date, status, previousStatus);
        await PublishLoggedAsync(habit, log, previousStatus, ct);
        return (ToDto(log), created);
    }

    public async Task<IReadOnlyList<ActivityLogDto>> GetHabitLogsAsync(
        Guid userId, Guid habitId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        await habits.FindAsync(userId, habitId, tracking: false, ct); // 404 if not own
        var (start, end) = await ResolveRangeAsync(userId, from, to, ct);
        return await db.Logs.AsNoTracking()
            .Where(l => l.HabitId == habitId && l.LogDate >= start && l.LogDate <= end)
            .OrderBy(l => l.LogDate)
            .Select(l => ToDto(l))
            .ToListAsync(ct);
    }

    /// <summary>All of a user's logs in a date range (internal, for Recommendation).</summary>
    public async Task<IReadOnlyList<ActivityLogDto>> GetUserLogsAsync(Guid userId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var (start, end) = await ResolveRangeAsync(userId, from, to, ct);
        return await db.Logs.AsNoTracking()
            .Where(l => l.UserId == userId && l.LogDate >= start && l.LogDate <= end)
            .OrderBy(l => l.LogDate).ThenBy(l => l.HabitId)
            .Select(l => ToDto(l))
            .ToListAsync(ct);
    }

    /// <summary>Today's habits and their status. Default date = today in the user's timezone.</summary>
    public async Task<TodayDto> GetTodayAsync(Guid userId, DateOnly? date, CancellationToken ct)
    {
        var zone = await users.GetTimeZoneAsync(userId, ct);
        var day = date ?? UserTime.Today(zone, clock);
        var weekStart = ScheduleRules.WeekStart(day);
        var weekEnd = weekStart.AddDays(6);

        var activeHabits = await db.Habits.AsNoTracking()
            .Where(h => h.UserId == userId && !h.IsArchived && h.StartDate <= day)
            .OrderBy(h => h.PreferredTime == null).ThenBy(h => h.PreferredTime).ThenBy(h => h.CreatedAt)
            .ToListAsync(ct);
        var weekLogs = await db.Logs.AsNoTracking()
            .Where(l => l.UserId == userId && l.LogDate >= weekStart && l.LogDate <= weekEnd)
            .ToListAsync(ct);

        var items = activeHabits.Select(h =>
        {
            var todayLog = weekLogs.FirstOrDefault(l => l.HabitId == h.Id && l.LogDate == day);
            var schedule = h.Schedule;
            WeekProgressDto? progress = null;
            var scheduled = ScheduleRules.IsScheduledOn(schedule, day);

            if (schedule.FrequencyType == FrequencyType.TimesPerWeek)
            {
                var done = weekLogs.Count(l => l.HabitId == h.Id && l.Status == LogStatus.Done);
                var target = schedule.TimesPerWeek ?? 1;
                progress = new WeekProgressDto(done, target);
                scheduled = done < target || todayLog is not null;
            }

            return new TodayItemDto(h.Id, h.Name, h.Category, h.PreferredTime, scheduled,
                todayLog?.Status, todayLog?.Id, todayLog?.Source, progress);
        }).ToList();

        return new TodayDto(day, items);
    }

    /// <summary>
    /// When was it done? Missed → no time. Explicit time → that time and its local hour.
    /// Today without a time → now. A past day without a time → 12:00 local on that day, but the
    /// hour is left null because it's only an estimate, so the timing recommendation doesn't learn from it.
    /// </summary>
    private (DateTimeOffset? CompletedAt, short? LocalHour) CompletionTime(
        LogStatus status, DateTimeOffset? given, DateOnly date, DateOnly today, TimeZoneInfo zone)
    {
        if (status == LogStatus.Missed)
            return (null, null);
        if (given is { } explicitTime)
            return (explicitTime.ToUniversalTime(), UserTime.LocalHour(explicitTime, zone));
        if (date == today)
        {
            var now = clock.GetUtcNow();
            return (now, UserTime.LocalHour(now, zone));
        }
        return (UserTime.Midday(date, zone), null);
    }

    private async Task<(DateOnly From, DateOnly To)> ResolveRangeAsync(Guid userId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var end = to ?? UserTime.Today(await users.GetTimeZoneAsync(userId, ct), clock);
        var start = from ?? end.AddDays(-(DefaultRangeDays - 1));
        if (start > end)
            throw new ValidationException("Validation failed.", ["from: must be on or before 'to'."]);
        if (end.DayNumber - start.DayNumber + 1 > MaxRangeDays)
            throw new ValidationException("Validation failed.", [$"from: the range can be at most {MaxRangeDays} days."]);
        return (start, end);
    }

    /// <summary>activity.logged carries the challenges the habit is linked to, so Analytics can update leaderboards.</summary>
    public async Task PublishLoggedAsync(Habit habit, ActivityLog log, LogStatus? previousStatus, CancellationToken ct)
    {
        var links = habit.ChallengeLinks.Select(l => new ChallengeRef(l.ChallengeId, l.CommunityId)).ToList();
        await events.PublishAsync(eventFactory.Create(EventTypes.ActivityLogged, EventSources.Activity,
            new ActivityLoggedPayload(log.Id, log.HabitId, habit.Category, log.LogDate, log.Status, previousStatus, log.Source,
                log.CompletedAt, log.LocalHour, log.Value, log.Unit, links), log.UserId), ct);
    }

    public static ActivityLogDto ToDto(ActivityLog l) =>
        new(l.Id, l.HabitId, l.LogDate, l.Status, l.Source, l.CompletedAt, l.LocalHour, l.Value, l.Unit, l.Provider);
}
