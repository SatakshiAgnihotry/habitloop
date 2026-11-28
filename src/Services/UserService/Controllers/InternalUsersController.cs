using HabitLoop.Shared.Api;
using HabitLoop.UserService.Contracts;
using HabitLoop.UserService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HabitLoop.UserService.Controllers;

/// <summary>
/// Service-to-service endpoints. Not reachable from the internet: the ALB (AWS) and nginx (local)
/// only forward <c>/api/*</c>, and the ECS security group only allows other HabitLoop tasks.
/// </summary>
[ApiController]
[Route("internal/users")]
[AllowAnonymous]
[Tags("Internal")]
[Produces("application/json")]
public sealed class InternalUsersController(IUserAccountService accounts) : ControllerBase
{
    /// <summary>Timezone, display name and interests for a user (used by Activity, Analytics, Recommendation).</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ApiResponse<InternalUserDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<InternalUserDto>.Ok(await accounts.GetInternalAsync(id, ct)));
}
