using HabitLoop.ChallengeService.Contracts;
using HabitLoop.ChallengeService.Services;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HabitLoop.ChallengeService.Controllers;

[ApiController]
[Route("internal")]
[AllowAnonymous]
[Tags("Internal")]
[Produces("application/json")]
public sealed class InternalController(CommunitiesService communities, ChallengesService challenges) : ControllerBase
{
    /// <summary>Tenant check for other services: 200 = member, 404 = not a member.</summary>
    [HttpGet("communities/{communityId:guid}/members/{userId:guid}")]
    public async Task<ActionResult<ApiResponse<MemberDto>>> GetMember(Guid communityId, Guid userId, CancellationToken ct) =>
        ApiResponse<MemberDto>.Ok(await communities.FindMemberAsync(communityId, userId, ct)
                                  ?? throw new NotFoundException("Not a member."));

    /// <summary>Activity uses this before linking a habit to a challenge: 404 = not joined.</summary>
    [HttpGet("challenges/{challengeId:guid}/participants/{userId:guid}")]
    public async Task<ActionResult<ApiResponse<ParticipationDto>>> GetParticipant(Guid challengeId, Guid userId, CancellationToken ct) =>
        ApiResponse<ParticipationDto>.Ok(await challenges.FindParticipationAsync(challengeId, userId, ct)
                                         ?? throw new NotFoundException("Not a participant."));

    [HttpGet("users/{userId:guid}/communities")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<UserCommunityDto>>>> UserCommunities(Guid userId, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<UserCommunityDto>>.Ok(await communities.ListUserCommunitiesAsync(userId, ct));

    /// <summary>Public, active/upcoming challenges in the user's communities that they haven't joined (Recommendation).</summary>
    [HttpGet("challenges/discover")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ChallengeDto>>>> DiscoverChallenges(
        [FromQuery] Guid userId, [FromQuery] string? categories, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<ChallengeDto>>.Ok(
            await challenges.DiscoverForUserAsync(userId, ParseCategories(categories), ct));

    /// <summary>Public communities the user hasn't joined (Recommendation).</summary>
    [HttpGet("communities/discover")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CommunityDto>>>> DiscoverCommunities(
        [FromQuery] Guid userId, [FromQuery] string? categories, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<CommunityDto>>.Ok(
            await communities.DiscoverAsync(userId, ParseCategories(categories), ct));

    /// <summary>Recommendation "Accept" on a Challenge suggestion. Emits challenge.joined.</summary>
    [HttpPost("challenges/{challengeId:guid}/participants")]
    public async Task<ActionResult<ApiResponse<ChallengeDto>>> AddParticipant(
        Guid challengeId, InternalJoinRequest request, CancellationToken ct) =>
        ApiResponse<ChallengeDto>.Ok(
            await challenges.AddParticipantInternalAsync(challengeId, request.UserId!.Value, request.DisplayName.Trim(), ct), "Joined.");

    /// <summary>Recommendation "Accept" on a Community suggestion (public communities only).</summary>
    [HttpPost("communities/{communityId:guid}/members")]
    public async Task<ActionResult<ApiResponse<CommunityDto>>> AddMember(
        Guid communityId, InternalJoinRequest request, CancellationToken ct) =>
        ApiResponse<CommunityDto>.Ok(
            await communities.AddMemberInternalAsync(communityId, request.UserId!.Value, request.DisplayName.Trim(), ct), "Joined.");

    /// <summary>"Running,Yoga" → [Running, Yoga]. Unknown names → 400.</summary>
    private static IReadOnlyCollection<ActivityCategory>? ParseCategories(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var result = new HashSet<ActivityCategory>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse<ActivityCategory>(part, ignoreCase: true, out var category) || int.TryParse(part, out _))
                throw new ValidationException("Validation failed.", [$"categories: '{part}' is not a category."]);
            result.Add(category);
        }
        return result;
    }
}
