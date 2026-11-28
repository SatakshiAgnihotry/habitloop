using HabitLoop.RecommendationService.Contracts;
using HabitLoop.RecommendationService.Domain;
using HabitLoop.RecommendationService.Services;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HabitLoop.RecommendationService.Controllers;

/// <summary>My suggestions (timing, frequency, weak weekday, challenges and communities), with Accept / Dismiss.</summary>
[ApiController]
[Route("api/recommendations")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
public sealed class RecommendationsController(RecommendationsService recommendations, ICurrentUser user) : ControllerBase
{
    /// <summary>My stored suggestions, optionally only one status (New | Accepted | Dismissed).</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RecommendationDto>>>> List(
        [FromQuery] RecommendationStatus? status, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<RecommendationDto>>.Ok(await recommendations.ListAsync(user.UserId, status, ct));

    /// <summary>Run the rules now (the page calls this when it opens) and return all New suggestions.</summary>
    [HttpPost("refresh")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RecommendationDto>>>> Refresh(CancellationToken ct) =>
        ApiResponse<IReadOnlyList<RecommendationDto>>.Ok(await recommendations.RefreshAsync(user.UserId, ct), "Recommendations refreshed.");

    /// <summary>Accept: applies the change (new schedule, or join the challenge/community). Emits recommendation.accepted. 409 if not New or no longer possible.</summary>
    [HttpPost("{id:guid}/accept")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<RecommendationDto>>> Accept(Guid id, CancellationToken ct) =>
        ApiResponse<RecommendationDto>.Ok(
            await recommendations.AcceptAsync(user.UserId, user.DisplayName ?? "Member", id, ct), "Recommendation accepted.");

    /// <summary>Dismiss: not suggested again for 7 days. 409 if not New.</summary>
    [HttpPost("{id:guid}/dismiss")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<RecommendationDto>>> Dismiss(Guid id, CancellationToken ct) =>
        ApiResponse<RecommendationDto>.Ok(await recommendations.DismissAsync(user.UserId, id, ct), "Recommendation dismissed.");
}
