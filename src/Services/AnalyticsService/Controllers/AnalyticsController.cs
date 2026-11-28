using HabitLoop.AnalyticsService.Contracts;
using HabitLoop.AnalyticsService.Services;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Auth;
using HabitLoop.Shared.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HabitLoop.AnalyticsService.Controllers;

/// <summary>My streaks and completion, per habit. Always the user in the JWT.</summary>
[ApiController]
[Route("api/analytics")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
public sealed class AnalyticsController(AnalyticsQueries queries, ICurrentUser user) : ControllerBase
{
    /// <summary>Streaks, completion % and the last 30 days for all my active habits.</summary>
    [HttpGet("me/summary")]
    public async Task<ActionResult<ApiResponse<SummaryDto>>> Summary(CancellationToken ct) =>
        ApiResponse<SummaryDto>.Ok(await queries.GetSummaryAsync(user.UserId, ct));

    /// <summary>One habit: trend (30 days), completion by hour of day and by weekday. 404 if not mine.</summary>
    [HttpGet("habits/{id:guid}")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<HabitStatsDto>>> Habit(Guid id, CancellationToken ct) =>
        ApiResponse<HabitStatsDto>.Ok(await queries.GetHabitStatsAsync(user.UserId, id, ct));
}

/// <summary>Community data: needs membership (checked with the Challenge Service).</summary>
[ApiController]
[Route("api/analytics")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
public sealed class CommunityAnalyticsController(AnalyticsQueries queries, ICurrentUser user) : ControllerBase
{
    /// <summary>Challenge leaderboard in the active community (X-Community-Id). 403 if not a member.</summary>
    [HttpGet("challenges/{id:guid}/leaderboard")]
    [RequiresCommunity]
    public async Task<ActionResult<ApiResponse<LeaderboardDto>>> Leaderboard(Guid id, CancellationToken ct) =>
        ApiResponse<LeaderboardDto>.Ok(await queries.GetLeaderboardAsync(user.UserId, CommunityHeader.GetRequired(HttpContext), id, ct));

    /// <summary>Group trends for a community: active members and Done logs per week, totals per category. 403 if not a member.</summary>
    [HttpGet("communities/{id:guid}/cohorts")]
    public async Task<ActionResult<ApiResponse<CohortsDto>>> Cohorts(Guid id, [FromQuery] int weeks = 6, CancellationToken ct = default) =>
        ApiResponse<CohortsDto>.Ok(await queries.GetCohortsAsync(user.UserId, id, weeks, ct));
}
