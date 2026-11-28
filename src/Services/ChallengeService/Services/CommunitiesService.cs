using System.Security.Cryptography;
using HabitLoop.ChallengeService.Contracts;
using HabitLoop.ChallengeService.Data;
using HabitLoop.ChallengeService.Domain;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Errors;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.ChallengeService.Services;

/// <summary>Communities (= tenants) and memberships. Communities themselves are not tenant-filtered.</summary>
public sealed class CommunitiesService(ChallengeDbContext db, TimeProvider clock, ILogger<CommunitiesService> logger)
{
    private const string InviteCodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int InviteCodeLength = 8;
    private const int DiscoverLimit = 50;

    public async Task<IReadOnlyList<CommunityDto>> ListMineAsync(Guid userId, CancellationToken ct) =>
        await Project(db.Communities.Where(c => db.Memberships.Any(m => m.CommunityId == c.Id && m.UserId == userId))
                .OrderBy(c => c.Name), userId)
            .ToListAsync(ct);

    /// <summary>Public communities the user has not joined, optionally of one category.</summary>
    public async Task<IReadOnlyList<CommunityDto>> DiscoverAsync(
        Guid userId, IReadOnlyCollection<ActivityCategory>? categories, CancellationToken ct)
    {
        var query = db.Communities.Where(c => c.Visibility == Visibility.Public
                                              && !db.Memberships.Any(m => m.CommunityId == c.Id && m.UserId == userId));
        if (categories is { Count: > 0 })
            query = query.Where(c => c.Category != null && categories.Contains(c.Category.Value));

        var ordered = query
            .OrderByDescending(c => db.Memberships.Count(m => m.CommunityId == c.Id)).ThenBy(c => c.Name)
            .Take(DiscoverLimit);
        return await Project(ordered, userId).ToListAsync(ct);
    }

    public async Task<CommunityDto> CreateAsync(Guid userId, string displayName, CreateCommunityRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var community = new Community
        {
            Name = request.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Category = request.Category,
            Visibility = request.Visibility,
            InviteCode = request.Visibility == Visibility.Private ? await NewInviteCodeAsync(ct) : null,
            OwnerUserId = userId,
            CreatedAt = now,
        };
        db.Communities.Add(community);
        db.Memberships.Add(new CommunityMembership
        {
            CommunityId = community.Id, UserId = userId, DisplayName = displayName, Role = CommunityRole.Owner, JoinedAt = now,
        });
        await db.SaveChangesAsync(ct);

        logger.LogInformation("CommunityCreated {CommunityId} ({Visibility}) by {UserId}", community.Id, community.Visibility, userId);
        return await GetDtoAsync(community.Id, userId, ct);
    }

    /// <summary>A public community is visible to anyone; a private one only to members (404 otherwise, so it isn't revealed).</summary>
    public async Task<CommunityDto> GetAsync(Guid userId, Guid communityId, CancellationToken ct)
    {
        var dto = await Project(db.Communities.Where(c => c.Id == communityId), userId).FirstOrDefaultAsync(ct);
        if (dto is null || (dto.Visibility == Visibility.Private && dto.MyRole is null))
            throw new NotFoundException("Community not found.");
        return dto;
    }

    public async Task<IReadOnlyList<MemberDto>> GetMembersAsync(Guid userId, Guid communityId, CancellationToken ct)
    {
        await GetAsync(userId, communityId, ct); // 404 for unknown / hidden private community
        if (!await IsMemberAsync(communityId, userId, ct))
            throw new ForbiddenException("You are not a member of this community.");

        return await db.Memberships
            .Where(m => m.CommunityId == communityId)
            .OrderBy(m => m.DisplayName)
            .Select(m => new MemberDto(m.UserId, m.DisplayName, m.Role, m.JoinedAt))
            .ToListAsync(ct);
    }

    /// <summary>Join a public community. Private ones need the invite code (403 here).</summary>
    public async Task<CommunityDto> JoinPublicAsync(Guid userId, string displayName, Guid communityId, CancellationToken ct)
    {
        var community = await db.Communities.AsNoTracking().FirstOrDefaultAsync(c => c.Id == communityId, ct)
                        ?? throw new NotFoundException("Community not found.");
        if (await IsMemberAsync(communityId, userId, ct))
            throw new ConflictException("You are already a member of this community.");
        if (community.Visibility == Visibility.Private)
            throw new ForbiddenException("This community is private. Join it with its invite code.");

        await AddMemberAsync(community, userId, displayName, ct);
        return await GetDtoAsync(communityId, userId, ct);
    }

    public async Task<CommunityDto> JoinByCodeAsync(Guid userId, string displayName, string inviteCode, CancellationToken ct)
    {
        var code = inviteCode.Trim().ToUpperInvariant();
        var community = await db.Communities.AsNoTracking().FirstOrDefaultAsync(c => c.InviteCode == code, ct)
                        ?? throw new NotFoundException("No community has this invite code.");

        await AddMemberAsync(community, userId, displayName, ct);
        return await GetDtoAsync(community.Id, userId, ct);
    }

    public Task<MemberDto?> FindMemberAsync(Guid communityId, Guid userId, CancellationToken ct) =>
        db.Memberships
            .Where(m => m.CommunityId == communityId && m.UserId == userId)
            .Select(m => new MemberDto(m.UserId, m.DisplayName, m.Role, m.JoinedAt))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<UserCommunityDto>> ListUserCommunitiesAsync(Guid userId, CancellationToken ct) =>
        await (from m in db.Memberships
               join c in db.Communities on m.CommunityId equals c.Id
               where m.UserId == userId
               orderby c.Name
               select new UserCommunityDto(c.Id, c.Name, c.Category, m.Role))
            .ToListAsync(ct);

    /// <summary>Recommendation "Accept" on a Community suggestion. Public communities only.</summary>
    public async Task<CommunityDto> AddMemberInternalAsync(Guid communityId, Guid userId, string displayName, CancellationToken ct)
    {
        var community = await db.Communities.AsNoTracking().FirstOrDefaultAsync(c => c.Id == communityId, ct)
                        ?? throw new NotFoundException("Community not found.");
        if (community.Visibility == Visibility.Private)
            throw new ForbiddenException("Private communities can only be joined with their invite code.");

        await AddMemberAsync(community, userId, displayName, ct);
        return await GetDtoAsync(communityId, userId, ct);
    }

    public Task<bool> IsMemberAsync(Guid communityId, Guid userId, CancellationToken ct) =>
        db.Memberships.AnyAsync(m => m.CommunityId == communityId && m.UserId == userId, ct);

    private async Task AddMemberAsync(Community community, Guid userId, string displayName, CancellationToken ct)
    {
        if (await IsMemberAsync(community.Id, userId, ct))
            throw new ConflictException("You are already a member of this community.");

        db.Memberships.Add(new CommunityMembership
        {
            CommunityId = community.Id, UserId = userId, DisplayName = displayName,
            Role = CommunityRole.Member, JoinedAt = clock.GetUtcNow(),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("You are already a member of this community.");
        }
        logger.LogInformation("CommunityJoined {CommunityId} by {UserId}", community.Id, userId);
    }

    private async Task<CommunityDto> GetDtoAsync(Guid communityId, Guid userId, CancellationToken ct) =>
        await Project(db.Communities.Where(c => c.Id == communityId), userId).FirstAsync(ct);

    private IQueryable<CommunityDto> Project(IQueryable<Community> communities, Guid userId) =>
        communities.Select(c => new CommunityDto(
            c.Id,
            c.Name,
            c.Description,
            c.Category,
            c.Visibility,
            c.Visibility == Visibility.Private && db.Memberships.Any(m => m.CommunityId == c.Id && m.UserId == userId)
                ? c.InviteCode
                : null,
            db.Memberships.Count(m => m.CommunityId == c.Id),
            db.Memberships.Where(m => m.CommunityId == c.Id && m.UserId == userId).Select(m => (CommunityRole?)m.Role).FirstOrDefault(),
            c.CreatedAt));

    private async Task<string> NewInviteCodeAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = new string(RandomNumberGenerator.GetItems(InviteCodeAlphabet.AsSpan(), InviteCodeLength));
            if (!await db.Communities.AnyAsync(c => c.InviteCode == code, ct))
                return code;
        }
        throw new InvalidOperationException("Could not generate a unique invite code.");
    }
}
