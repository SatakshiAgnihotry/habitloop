using System.Security.Claims;
using HabitLoop.Shared.Errors;
using Microsoft.AspNetCore.Http;

namespace HabitLoop.Shared.Auth;

/// <summary>
/// The logged-in user, read from the JWT. Personal data is always filtered by <see cref="UserId"/>;
/// never trust a user ID sent in a request body or route.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>The user's ID from the <c>sub</c> claim. Throws 401 if not logged in.</summary>
    Guid UserId { get; }

    string? Email { get; }
    string? DisplayName { get; }
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId => Principal.GetUserId() ?? throw new UnauthorizedException();

    public string? Email => Principal?.FindFirstValue(HabitLoopClaims.Email);

    public string? DisplayName => Principal?.FindFirstValue(HabitLoopClaims.DisplayName);
}

public static class ClaimsPrincipalExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal? principal) =>
        Guid.TryParse(principal?.FindFirstValue(HabitLoopClaims.UserId), out var id) ? id : null;
}
