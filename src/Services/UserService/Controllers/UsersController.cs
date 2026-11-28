using HabitLoop.Shared.Api;
using HabitLoop.Shared.Auth;
using HabitLoop.UserService.Contracts;
using HabitLoop.UserService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HabitLoop.UserService.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
public sealed class UsersController(IUserAccountService accounts, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>The logged-in user's profile.</summary>
    [HttpGet("me")]
    [ProducesResponseType<ApiResponse<UserProfileDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMe(CancellationToken ct) =>
        Ok(ApiResponse<UserProfileDto>.Ok(await accounts.GetProfileAsync(currentUser.UserId, ct)));

    /// <summary>Update display name, timezone and interests (all fields are replaced).</summary>
    [HttpPut("me")]
    [ProducesResponseType<ApiResponse<UserProfileDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateMe(UpdateProfileRequest request, CancellationToken ct) =>
        Ok(ApiResponse<UserProfileDto>.Ok(
            await accounts.UpdateProfileAsync(currentUser.UserId, request, ct), "Profile updated."));

    /// <summary>Remember which community the user switched to (used to restore the switcher on next login).</summary>
    [HttpPut("me/active-community")]
    [ProducesResponseType<ApiResponse<UserProfileDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetActiveCommunity(SetActiveCommunityRequest request, CancellationToken ct) =>
        Ok(ApiResponse<UserProfileDto>.Ok(
            await accounts.SetActiveCommunityAsync(currentUser.UserId, request.CommunityId, ct), "Active community saved."));
}
