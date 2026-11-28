using HabitLoop.Shared.Errors;
using Microsoft.AspNetCore.Http;

namespace HabitLoop.Shared.Tenancy;

/// <summary>
/// Reads the active community from <c>X-Community-Id</c>.
/// This only parses the header. Checking that the user is a member happens in the
/// Challenge Service (tenant middleware) or, for other services, by calling
/// Challenge's internal membership endpoint (see docs/contracts/api.md).
/// </summary>
public static class CommunityHeader
{
    public static Guid? TryGet(HttpContext context) =>
        Guid.TryParse(context.Request.Headers[HabitLoopHeaders.CommunityId].ToString(), out var id) ? id : null;

    /// <summary>Returns the community ID, or throws 400 if the header is missing or not a GUID.</summary>
    public static Guid GetRequired(HttpContext context) =>
        TryGet(context) ?? throw new ValidationException(
            $"The '{HabitLoopHeaders.CommunityId}' header is required and must be a community ID.");
}
