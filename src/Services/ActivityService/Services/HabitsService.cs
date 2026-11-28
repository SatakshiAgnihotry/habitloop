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

/// <summary>Habit setup: create/edit/archive, schedules and challenge links. Always scoped to one user.</summary>
public sealed class HabitsService(
    ActivityDbContext db,
    IUserDirectory users,
    IChallengeDirectory challenges,
    IEventBus events,
    EventFactory eventFactory,
    TimeProvider clock,
    ILogger<HabitsService> logger)
{
    public async Task<IReadOnlyList<HabitDto>> ListAsync(Guid userId, bool includeArchived, CancellationToken ct)
    {
        var query = db.Habits.AsNoTracking().Include(h => h.ChallengeLinks).Where(h => h.UserId == userId);
        if (!includeArchived)
            query = query.Where(h => !h.IsArchived);
        var habits = await query.OrderBy(h => h.CreatedAt).ToListAsync(ct);
        return habits.Select(ToDto).ToList();
    }

    public async Task<HabitDto> GetAsync(Guid userId, Guid habitId, CancellationToken ct) =>
        ToDto(await FindAsync(userId, habitId, tracking: false, ct));

    public async Task<HabitDto> CreateAsync(Guid userId, CreateHabitRequest request, CancellationToken ct)
    {
        var errors = new List<string>();
        var schedule = ScheduleRules.Normalize(request.Schedule!, "schedule", errors);
        ScheduleRules.ValidateTarget(request.TargetValue, request.TargetUnit, errors);
        var zone = await users.GetTimeZoneAsync(userId, ct);
        var today = UserTime.Today(zone, clock);
        var startDate = request.StartDate ?? today;
        if (startDate > today)
            errors.Add("startDate: can't be in the future.");
        else if (startDate < today.AddDays(-CreateHabitRequest.MaxBackdateDays))
            errors.Add($"startDate: can be at most {CreateHabitRequest.MaxBackdateDays} days in the past.");
        ThrowIfAny(errors);

        var now = clock.GetUtcNow();
        var habit = new Habit
        {
            UserId = userId,
            Name = request.Name.Trim(),
            Description = Clean(request.Description),
            Category = request.Category!.Value,
            Schedule = schedule,
            TargetValue = request.TargetValue,
            TargetUnit = request.TargetUnit?.Trim().ToLowerInvariant(),
            StartDate = startDate,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Habits.Add(habit);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("HabitCreated {HabitId} for {UserId}", habit.Id, userId);
        await events.PublishAsync(eventFactory.Create(EventTypes.HabitCreated, EventSources.Activity,
            new HabitCreatedPayload(habit.Id, habit.Name, habit.Category, habit.Schedule, habit.TargetValue, habit.TargetUnit,
                habit.StartDate), userId), ct);
        return ToDto(habit);
    }

    /// <summary>Name, description, category and target. The schedule has its own endpoint (it emits an event).</summary>
    public async Task<HabitDto> UpdateAsync(Guid userId, Guid habitId, UpdateHabitRequest request, CancellationToken ct)
    {
        var errors = new List<string>();
        ScheduleRules.ValidateTarget(request.TargetValue, request.TargetUnit, errors);
        ThrowIfAny(errors);

        var habit = await FindActiveAsync(userId, habitId, ct);
        habit.Name = request.Name.Trim();
        habit.Description = Clean(request.Description);
        habit.Category = request.Category!.Value;
        habit.TargetValue = request.TargetValue;
        habit.TargetUnit = request.TargetUnit?.Trim().ToLowerInvariant();
        habit.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return ToDto(habit);
    }

    /// <summary>Soft delete: the habit and its history stay, but it is no longer scheduled or counted.</summary>
    public async Task ArchiveAsync(Guid userId, Guid habitId, CancellationToken ct)
    {
        var habit = await FindAsync(userId, habitId, tracking: true, ct);
        if (habit.IsArchived)
            return;

        var zone = await users.GetTimeZoneAsync(userId, ct);
        habit.IsArchived = true;
        habit.ArchivedAt = habit.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);

        logger.LogInformation("HabitArchived {HabitId} for {UserId}", habit.Id, userId);
        await events.PublishAsync(eventFactory.Create(EventTypes.HabitArchived, EventSources.Activity,
            new HabitArchivedPayload(habit.Id, UserTime.Today(zone, clock)), userId), ct);
    }

    /// <summary>Used by <c>PUT /api/habits/{id}/schedule</c> (reason User) and by Recommendation's Accept (reason Recommendation).</summary>
    public async Task<HabitDto> UpdateScheduleAsync(
        Guid userId, Guid habitId, HabitSchedule schedule, ScheduleChangeReason reason, Guid? recommendationId, CancellationToken ct)
    {
        var errors = new List<string>();
        var normalized = ScheduleRules.Normalize(schedule, "schedule", errors);
        ThrowIfAny(errors);

        var habit = await FindActiveAsync(userId, habitId, ct);
        var previous = habit.Schedule;
        habit.Schedule = normalized;
        habit.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);

        logger.LogInformation("HabitScheduleChanged {HabitId} for {UserId} ({Reason})", habit.Id, userId, reason);
        await events.PublishAsync(eventFactory.Create(EventTypes.HabitScheduleChanged, EventSources.Activity,
            new HabitScheduleChangedPayload(habit.Id, normalized, previous, reason, recommendationId), userId), ct);
        return ToDto(habit);
    }

    /// <summary>Link a habit to a challenge the user has joined (checked with the Challenge Service).</summary>
    public async Task<HabitDto> LinkChallengeAsync(Guid userId, Guid habitId, Guid challengeId, CancellationToken ct)
    {
        var habit = await FindActiveAsync(userId, habitId, ct);
        if (habit.ChallengeLinks.Any(l => l.ChallengeId == challengeId))
            throw new ConflictException("This habit is already linked to that challenge.");

        var participation = await challenges.GetParticipationAsync(challengeId, userId, ct)
                            ?? throw new ForbiddenException("You can only link a habit to a challenge you have joined.");

        habit.ChallengeLinks.Add(new HabitChallengeLink
        {
            HabitId = habit.Id,
            ChallengeId = challengeId,
            CommunityId = participation.CommunityId,
            UserId = userId,
            CreatedAt = clock.GetUtcNow(),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("This habit is already linked to that challenge.");
        }

        logger.LogInformation("HabitLinked {HabitId} to {ChallengeId}", habit.Id, challengeId);
        return ToDto(habit);
    }

    public async Task<HabitDto> UnlinkChallengeAsync(Guid userId, Guid habitId, Guid challengeId, CancellationToken ct)
    {
        var habit = await FindAsync(userId, habitId, tracking: true, ct);
        var link = habit.ChallengeLinks.FirstOrDefault(l => l.ChallengeId == challengeId)
                   ?? throw new NotFoundException("This habit is not linked to that challenge.");
        habit.ChallengeLinks.Remove(link);
        db.ChallengeLinks.Remove(link);
        await db.SaveChangesAsync(ct);
        return ToDto(habit);
    }

    /// <summary>404 if the habit doesn't exist or belongs to someone else (we don't reveal which).</summary>
    public async Task<Habit> FindAsync(Guid userId, Guid habitId, bool tracking, CancellationToken ct)
    {
        var query = db.Habits.Include(h => h.ChallengeLinks).Where(h => h.Id == habitId && h.UserId == userId);
        if (!tracking)
            query = query.AsNoTracking();
        return await query.FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Habit not found.");
    }

    private async Task<Habit> FindActiveAsync(Guid userId, Guid habitId, CancellationToken ct)
    {
        var habit = await FindAsync(userId, habitId, tracking: true, ct);
        if (habit.IsArchived)
            throw new ValidationException("This habit is archived and can't be changed.");
        return habit;
    }

    public static HabitDto ToDto(Habit h) => new(
        h.Id, h.Name, h.Description, h.Category, h.Schedule, h.TargetValue, h.TargetUnit, h.StartDate, h.IsArchived,
        h.CreatedAt, h.ChallengeLinks.OrderBy(l => l.CreatedAt).Select(l => new ChallengeRef(l.ChallengeId, l.CommunityId)).ToList());

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static void ThrowIfAny(List<string> errors)
    {
        if (errors.Count > 0)
            throw new ValidationException("Validation failed.", errors);
    }
}
