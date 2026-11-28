using HabitLoop.ChallengeService.Contracts;
using HabitLoop.ChallengeService.Services;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Auth;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HabitLoop.ChallengeService.Controllers;

/// <summary>Communities: list, discover, create, join. No X-Community-Id needed here.</summary>
[ApiController]
[Route("api/communities")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
public sealed class CommunitiesController(CommunitiesService communities, ICurrentUser user) : ControllerBase
{
    /// <summary>Communities I belong to.</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CommunityDto>>>> ListMine(CancellationToken ct) =>
        ApiResponse<IReadOnlyList<CommunityDto>>.Ok(await communities.ListMineAsync(user.UserId, ct));

    /// <summary>Public communities I haven't joined yet, optionally for one category.</summary>
    [HttpGet("discover")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CommunityDto>>>> Discover(
        [FromQuery] ActivityCategory? category, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<CommunityDto>>.Ok(
            await communities.DiscoverAsync(user.UserId, category is { } c ? [c] : null, ct));

    /// <summary>Create a community. I become its Owner. A private one gets an invite code.</summary>
    [HttpPost]
    [ProducesResponseType<ApiResponse<CommunityDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateCommunityRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<CommunityDto>.Ok(
            await communities.CreateAsync(user.UserId, user.DisplayNameOrDefault(), request, ct), "Community created."));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<CommunityDto>>> Get(Guid id, CancellationToken ct) =>
        ApiResponse<CommunityDto>.Ok(await communities.GetAsync(user.UserId, id, ct));

    /// <summary>Members of a community I belong to (used to pick someone to invite).</summary>
    [HttpGet("{id:guid}/members")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MemberDto>>>> Members(Guid id, CancellationToken ct) =>
        ApiResponse<IReadOnlyList<MemberDto>>.Ok(await communities.GetMembersAsync(user.UserId, id, ct));

    /// <summary>Join a public community.</summary>
    [HttpPost("{id:guid}/join")]
    public async Task<ActionResult<ApiResponse<CommunityDto>>> Join(Guid id, CancellationToken ct) =>
        ApiResponse<CommunityDto>.Ok(await communities.JoinPublicAsync(user.UserId, user.DisplayNameOrDefault(), id, ct), "Joined.");

    /// <summary>Join a private community with its invite code.</summary>
    [HttpPost("join-by-code")]
    public async Task<ActionResult<ApiResponse<CommunityDto>>> JoinByCode(JoinByCodeRequest request, CancellationToken ct) =>
        ApiResponse<CommunityDto>.Ok(
            await communities.JoinByCodeAsync(user.UserId, user.DisplayNameOrDefault(), request.InviteCode, ct), "Joined.");
}

/// <summary>Challenges of the active community (X-Community-Id). Membership is checked by the tenant middleware.</summary>
[ApiController]
[Route("api/challenges")]
[Authorize]
[RequiresCommunity]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status403Forbidden)]
public sealed class ChallengesController(ChallengesService challenges, ICurrentUser user) : ControllerBase
{
    /// <summary>Feed: public challenges plus private ones I'm in or invited to.</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ChallengeDto>>>> Feed(CancellationToken ct) =>
        ApiResponse<IReadOnlyList<ChallengeDto>>.Ok(await challenges.ListFeedAsync(user.UserId, ct));

    /// <summary>Create a challenge in the active community. I join it automatically.</summary>
    [HttpPost]
    [ProducesResponseType<ApiResponse<ChallengeDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateChallengeRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<ChallengeDto>.Ok(
            await challenges.CreateAsync(user.UserId, user.DisplayNameOrDefault(), request, ct), "Challenge created."));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<ChallengeDto>>> Get(Guid id, CancellationToken ct) =>
        ApiResponse<ChallengeDto>.Ok(await challenges.GetAsync(user.UserId, id, ct));

    /// <summary>Join a public challenge (a private one needs an invite).</summary>
    [HttpPost("{id:guid}/join")]
    public async Task<ActionResult<ApiResponse<ChallengeDto>>> Join(Guid id, CancellationToken ct) =>
        ApiResponse<ChallengeDto>.Ok(await challenges.JoinAsync(user.UserId, user.DisplayNameOrDefault(), id, ct), "Joined.");

    /// <summary>Invite another member of the community (I must be a participant).</summary>
    [HttpPost("{id:guid}/invites")]
    [ProducesResponseType<ApiResponse<InviteDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Invite(Guid id, CreateInviteRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<InviteDto>.Ok(
            await challenges.InviteAsync(user.UserId, user.DisplayNameOrDefault(), id, request.InviteeUserId!.Value, ct),
            "Invite sent."));
}

/// <summary>My challenge invites in the active community.</summary>
[ApiController]
[Route("api/invites")]
[Authorize]
[RequiresCommunity]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status403Forbidden)]
public sealed class InvitesController(ChallengesService challenges, ICurrentUser user) : ControllerBase
{
    /// <summary>My pending invites.</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<InviteDto>>>> ListMine(CancellationToken ct) =>
        ApiResponse<IReadOnlyList<InviteDto>>.Ok(await challenges.ListMyPendingInvitesAsync(user.UserId, ct));

    [HttpPost("{id:guid}/accept")]
    public async Task<ActionResult<ApiResponse<ChallengeDto>>> Accept(Guid id, CancellationToken ct) =>
        ApiResponse<ChallengeDto>.Ok(
            await challenges.AcceptInviteAsync(user.UserId, user.DisplayNameOrDefault(), id, ct), "Invite accepted.");

    [HttpPost("{id:guid}/decline")]
    public async Task<ActionResult<ApiResponse<InviteDto>>> Decline(Guid id, CancellationToken ct) =>
        ApiResponse<InviteDto>.Ok(await challenges.DeclineInviteAsync(user.UserId, id, ct), "Invite declined.");
}

internal static class CurrentUserExtensions
{
    /// <summary>The JWT "name" claim, copied into memberships/participants (this service has no user table).</summary>
    public static string DisplayNameOrDefault(this ICurrentUser user) =>
        string.IsNullOrWhiteSpace(user.DisplayName) ? "Member" : user.DisplayName.Trim();
}
