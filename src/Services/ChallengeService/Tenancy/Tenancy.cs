using HabitLoop.ChallengeService.Data;
using HabitLoop.Shared.Auth;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.ChallengeService.Tenancy;

/// <summary>The active community for this request. Set only by <see cref="TenantMiddleware"/> after the membership check.</summary>
public interface ITenantContext
{
    /// <summary>Null outside <c>[RequiresCommunity]</c> endpoints. Then tenant tables return no rows at all.</summary>
    Guid? CommunityId { get; }

    /// <summary>The active community, or a 400 if this endpoint has none.</summary>
    Guid RequiredCommunityId { get; }

    void Set(Guid communityId);
}

public sealed class TenantContext : ITenantContext
{
    public Guid? CommunityId { get; private set; }

    public Guid RequiredCommunityId => CommunityId
        ?? throw new ValidationException($"The '{HabitLoopHeaders.CommunityId}' header is required.");

    public void Set(Guid communityId) => CommunityId = communityId;
}

/// <summary>
/// Tenant isolation, step 1 of 2 (step 2 is the EF global query filter in <see cref="ChallengeDbContext"/>).
/// For endpoints marked <c>[RequiresCommunity]</c>:
///   header missing / not a UUID → 400; the user is not a member of that community → 403;
///   otherwise the community becomes the active tenant for the rest of the request.
/// Runs after authentication, so an anonymous call has already been answered with 401.
/// </summary>
public sealed class TenantMiddleware(RequestDelegate next, ILogger<TenantMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenant, ChallengeDbContext db)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<RequiresCommunityAttribute>() is null)
        {
            await next(context);
            return;
        }

        var communityId = CommunityHeader.GetRequired(context);
        var userId = context.User.GetUserId() ?? throw new UnauthorizedException();

        var isMember = await db.Memberships.AnyAsync(
            m => m.CommunityId == communityId && m.UserId == userId, context.RequestAborted);
        if (!isMember)
        {
            logger.LogWarning("TenantAccessDenied {UserId} is not a member of {CommunityId}", userId, communityId);
            throw new ForbiddenException("You are not a member of this community.");
        }

        tenant.Set(communityId);
        await next(context);
    }
}
