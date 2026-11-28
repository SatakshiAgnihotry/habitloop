using HabitLoop.ActivityService.Contracts;
using HabitLoop.ActivityService.Services;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Auth;
using HabitLoop.Shared.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HabitLoop.ActivityService.Controllers;

/// <summary>My habits, their schedules, logs and challenge links. Always filtered by the user in the JWT.</summary>
[ApiController]
[Route("api/habits")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
public sealed class HabitsController(HabitsService habits, LogsService logs, ICurrentUser user) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<HabitDto>>>> List(
        [FromQuery] bool includeArchived, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<HabitDto>>.Ok(await habits.ListAsync(user.UserId, includeArchived, ct));

    /// <summary>Create a habit. Its start date is today in my timezone unless startDate is given (up to 60 days back). Emits habit.created.</summary>
    [HttpPost]
    [ProducesResponseType<ApiResponse<HabitDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateHabitRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created,
            ApiResponse<HabitDto>.Ok(await habits.CreateAsync(user.UserId, request, ct), "Habit created."));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<HabitDto>>> Get(Guid id, CancellationToken ct) =>
        ApiResponse<HabitDto>.Ok(await habits.GetAsync(user.UserId, id, ct));

    /// <summary>Edit name, description, category and target (not the schedule).</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ApiResponse<HabitDto>>> Update(Guid id, UpdateHabitRequest request, CancellationToken ct) =>
        ApiResponse<HabitDto>.Ok(await habits.UpdateAsync(user.UserId, id, request, ct), "Habit updated.");

    /// <summary>Archive (soft delete). Emits habit.archived.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> Archive(Guid id, CancellationToken ct)
    {
        await habits.ArchiveAsync(user.UserId, id, ct);
        return ApiResponse.Ok("Habit archived.");
    }

    /// <summary>Change the schedule. Emits habit.schedule.changed (reason User).</summary>
    [HttpPut("{id:guid}/schedule")]
    public async Task<ActionResult<ApiResponse<HabitDto>>> UpdateSchedule(Guid id, HabitSchedule schedule, CancellationToken ct) =>
        ApiResponse<HabitDto>.Ok(
            await habits.UpdateScheduleAsync(user.UserId, id, schedule, ScheduleChangeReason.User, null, ct), "Schedule updated.");

    /// <summary>Mark a day Done or Missed. 201 for a new log, 200 when an existing day changed. Emits activity.logged.</summary>
    [HttpPost("{id:guid}/logs")]
    [ProducesResponseType<ApiResponse<ActivityLogDto>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiResponse<ActivityLogDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Log(Guid id, LogRequest request, CancellationToken ct)
    {
        var (log, created) = await logs.LogAsync(user.UserId, id, request, ct);
        return created
            ? StatusCode(StatusCodes.Status201Created, ApiResponse<ActivityLogDto>.Ok(log, "Logged."))
            : Ok(ApiResponse<ActivityLogDto>.Ok(log, "Log updated."));
    }

    /// <summary>Logs between two dates (default: the last 30 days).</summary>
    [HttpGet("{id:guid}/logs")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ActivityLogDto>>>> Logs(
        Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<ActivityLogDto>>.Ok(await logs.GetHabitLogsAsync(user.UserId, id, from, to, ct));

    /// <summary>Count this habit towards a challenge I've joined (403 if I haven't joined it).</summary>
    [HttpPost("{id:guid}/challenges/{challengeId:guid}")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<HabitDto>>> LinkChallenge(Guid id, Guid challengeId, CancellationToken ct) =>
        ApiResponse<HabitDto>.Ok(await habits.LinkChallengeAsync(user.UserId, id, challengeId, ct), "Linked.");

    [HttpDelete("{id:guid}/challenges/{challengeId:guid}")]
    public async Task<ActionResult<ApiResponse<HabitDto>>> UnlinkChallenge(Guid id, Guid challengeId, CancellationToken ct) =>
        ApiResponse<HabitDto>.Ok(await habits.UnlinkChallengeAsync(user.UserId, id, challengeId, ct), "Unlinked.");
}

[ApiController]
[Route("api/activity")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
public sealed class ActivityController(LogsService logs, ICurrentUser user) : ControllerBase
{
    /// <summary>Today's habits and their status (default: today in my timezone).</summary>
    [HttpGet("today")]
    public async Task<ActionResult<ApiResponse<TodayDto>>> Today([FromQuery] DateOnly? date, CancellationToken ct) =>
        ApiResponse<TodayDto>.Ok(await logs.GetTodayAsync(user.UserId, date, ct));
}

/// <summary>Service-to-service endpoints (Recommendation). Never routed by nginx/ALB.</summary>
[ApiController]
[Route("internal")]
[AllowAnonymous]
[Tags("Internal")]
[Produces("application/json")]
public sealed class InternalActivityController(HabitsService habits, LogsService logs) : ControllerBase
{
    [HttpGet("users/{userId:guid}/habits")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<HabitDto>>>> UserHabits(
        Guid userId, [FromQuery] bool includeArchived, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<HabitDto>>.Ok(await habits.ListAsync(userId, includeArchived, ct));

    [HttpGet("users/{userId:guid}/logs")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ActivityLogDto>>>> UserLogs(
        Guid userId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<ActivityLogDto>>.Ok(await logs.GetUserLogsAsync(userId, from, to, ct));

    /// <summary>Recommendation "Accept": apply a new schedule. 404 if the habit isn't the user's. Emits habit.schedule.changed (reason Recommendation).</summary>
    [HttpPut("habits/{habitId:guid}/schedule")]
    public async Task<ActionResult<ApiResponse<HabitDto>>> UpdateSchedule(
        Guid habitId, InternalScheduleRequest request, CancellationToken ct) =>
        ApiResponse<HabitDto>.Ok(await habits.UpdateScheduleAsync(request.UserId!.Value, habitId, request.Schedule!,
            ScheduleChangeReason.Recommendation, request.RecommendationId, ct), "Schedule updated.");
}
