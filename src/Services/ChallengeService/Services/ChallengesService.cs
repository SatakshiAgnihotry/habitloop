using HabitLoop.ChallengeService.Contracts;
using HabitLoop.ChallengeService.Data;
using HabitLoop.ChallengeService.Domain;
using HabitLoop.ChallengeService.Tenancy;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.ChallengeService.Services;

/// <summary>
/// Challenges, participants and invites. Everything here is inside the active community:
/// the EF global filter already limits <c>db.Challenges</c>, <c>db.Participants</c> and <c>db.Invites</c> to it.
/// The <c>*Internal*</c> methods are for other services and look across communities with <c>IgnoreQueryFilters()</c>.
/// </summary>
public sealed class ChallengesService(
    ChallengeDbContext db,
    ITenantContext tenant,
    IEventBus events,
    EventFactory eventFactory,
    TimeProvider clock,
    ILogger<ChallengesService> logger)
{
    private const int DiscoverLimit = 50;

    /// <summary>Feed: public challenges + private ones I'm in or invited to (active community only).</summary>
    public async Task<IReadOnlyList<ChallengeDto>> ListFeedAsync(Guid userId, CancellationToken ct) =>
        await Project(VisibleTo(userId).OrderBy(c => c.StartDate).ThenBy(c => c.Name), userId, db.Participants, db.Invites)
            .ToListAsync(ct);

    public async Task<ChallengeDto> CreateAsync(Guid userId, string displayName, CreateChallengeRequest request, CancellationToken ct)
    {
        var start = request.StartDate!.Value;
        var end = request.EndDate!.Value;
        var errors = new List<string>();
        if (end < start)
            errors.Add("endDate: must be on or after startDate.");
        else if (request.TargetDays > end.DayNumber - start.DayNumber + 1)
            errors.Add($"targetDays: must be at most the number of days in the challenge ({end.DayNumber - start.DayNumber + 1}).");
        if (errors.Count > 0)
            throw new ValidationException("Validation failed.", errors);

        var now = clock.GetUtcNow();
        var challenge = new Challenge
        {
            CommunityId = tenant.RequiredCommunityId,
            Name = request.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Category = request.Category!.Value,
            Visibility = request.Visibility,
            StartDate = start,
            EndDate = end,
            TargetDays = request.TargetDays!.Value,
            CreatedByUserId = userId,
            CreatedAt = now,
        };
        db.Challenges.Add(challenge);
        db.Participants.Add(NewParticipant(challenge, userId, displayName, now));
        await db.SaveChangesAsync(ct);

        logger.LogInformation("ChallengeCreated {ChallengeId} in {CommunityId} by {UserId}", challenge.Id, challenge.CommunityId, userId);
        await PublishJoinedAsync(challenge, userId, displayName, ct);
        return await GetAsync(userId, challenge.Id, ct);
    }

    /// <summary>404 if it's in another community (filter) or private and I'm neither in it nor invited.</summary>
    public async Task<ChallengeDto> GetAsync(Guid userId, Guid challengeId, CancellationToken ct) =>
        await Project(VisibleTo(userId).Where(c => c.Id == challengeId), userId, db.Participants, db.Invites).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Challenge not found.");

    /// <summary>Join a public challenge. A private one needs an invite (403).</summary>
    public async Task<ChallengeDto> JoinAsync(Guid userId, string displayName, Guid challengeId, CancellationToken ct)
    {
        var dto = await GetAsync(userId, challengeId, ct);
        if (dto.IsParticipant)
            throw new ConflictException("You have already joined this challenge.");
        if (dto.Visibility == Visibility.Private)
            throw new ForbiddenException("This challenge is private. Accept your invite to join it.");

        var challenge = await db.Challenges.AsNoTracking().FirstAsync(c => c.Id == challengeId, ct);
        await AddParticipantAsync(challenge, userId, displayName, ct);
        return await GetAsync(userId, challengeId, ct);
    }

    public async Task<InviteDto> InviteAsync(Guid inviterId, string inviterName, Guid challengeId, Guid inviteeId, CancellationToken ct)
    {
        var dto = await GetAsync(inviterId, challengeId, ct);
        if (!dto.IsParticipant)
            throw new ForbiddenException("Only participants can invite others to this challenge.");

        var communityId = tenant.RequiredCommunityId;
        if (!await db.Memberships.AnyAsync(m => m.CommunityId == communityId && m.UserId == inviteeId, ct))
            throw new ValidationException("Validation failed.", ["inviteeUserId: this user is not a member of the community."]);
        if (await db.Participants.AnyAsync(p => p.ChallengeId == challengeId && p.UserId == inviteeId, ct))
            throw new ConflictException("This user has already joined the challenge.");
        if (await db.Invites.AnyAsync(i => i.ChallengeId == challengeId && i.InviteeUserId == inviteeId && i.Status == InviteStatus.Pending, ct))
            throw new ConflictException("This user already has a pending invite to the challenge.");

        var invite = new ChallengeInvite
        {
            ChallengeId = challengeId,
            CommunityId = communityId,
            InviterUserId = inviterId,
            InviterDisplayName = inviterName,
            InviteeUserId = inviteeId,
            Status = InviteStatus.Pending,
            CreatedAt = clock.GetUtcNow(),
        };
        db.Invites.Add(invite);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("This user already has a pending invite to the challenge.");
        }

        logger.LogInformation("InviteCreated {InviteId} for {ChallengeId} to {InviteeUserId}", invite.Id, challengeId, inviteeId);
        return ToDto(invite, dto.Name);
    }

    /// <summary>My pending invites in the active community.</summary>
    public async Task<IReadOnlyList<InviteDto>> ListMyPendingInvitesAsync(Guid userId, CancellationToken ct) =>
        await (from i in db.Invites
               join c in db.Challenges on i.ChallengeId equals c.Id
               where i.InviteeUserId == userId && i.Status == InviteStatus.Pending
               orderby i.CreatedAt descending
               select new InviteDto(i.Id, i.ChallengeId, c.Name, i.CommunityId, i.InviterUserId, i.InviterDisplayName,
                   i.InviteeUserId, i.Status, i.CreatedAt, i.RespondedAt))
            .ToListAsync(ct);

    public async Task<ChallengeDto> AcceptInviteAsync(Guid userId, string displayName, Guid inviteId, CancellationToken ct)
    {
        var invite = await FindMyPendingInviteAsync(userId, inviteId, ct);
        var challenge = await db.Challenges.AsNoTracking().FirstAsync(c => c.Id == invite.ChallengeId, ct);

        invite.Status = InviteStatus.Accepted;
        invite.RespondedAt = clock.GetUtcNow();
        var alreadyIn = await db.Participants.AnyAsync(p => p.ChallengeId == challenge.Id && p.UserId == userId, ct);
        if (!alreadyIn)
            db.Participants.Add(NewParticipant(challenge, userId, displayName, invite.RespondedAt.Value));
        await db.SaveChangesAsync(ct);

        logger.LogInformation("InviteAccepted {InviteId} by {UserId}", inviteId, userId);
        if (!alreadyIn)
            await PublishJoinedAsync(challenge, userId, displayName, ct);
        return await GetAsync(userId, challenge.Id, ct);
    }

    public async Task<InviteDto> DeclineInviteAsync(Guid userId, Guid inviteId, CancellationToken ct)
    {
        var invite = await FindMyPendingInviteAsync(userId, inviteId, ct);
        invite.Status = InviteStatus.Declined;
        invite.RespondedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);

        var name = await db.Challenges.Where(c => c.Id == invite.ChallengeId).Select(c => c.Name).FirstAsync(ct);
        logger.LogInformation("InviteDeclined {InviteId} by {UserId}", inviteId, userId);
        return ToDto(invite, name);
    }

    public Task<ParticipationDto?> FindParticipationAsync(Guid challengeId, Guid userId, CancellationToken ct) =>
        db.Participants.IgnoreQueryFilters()
            .Where(p => p.ChallengeId == challengeId && p.UserId == userId)
            .Select(p => new ParticipationDto(p.ChallengeId, p.CommunityId, p.JoinedAt))
            .FirstOrDefaultAsync(ct);

    /// <summary>Public, active or upcoming challenges in the user's communities that they haven't joined (Recommendation).</summary>
    public async Task<IReadOnlyList<ChallengeDto>> DiscoverForUserAsync(
        Guid userId, IReadOnlyCollection<ActivityCategory>? categories, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var participants = db.Participants.IgnoreQueryFilters();
        var query = db.Challenges.IgnoreQueryFilters().Where(c =>
            c.Visibility == Visibility.Public
            && c.EndDate >= today
            && db.Memberships.Any(m => m.CommunityId == c.CommunityId && m.UserId == userId)
            && !participants.Any(p => p.ChallengeId == c.Id && p.UserId == userId));
        if (categories is { Count: > 0 })
            query = query.Where(c => categories.Contains(c.Category));

        return await Project(query.OrderBy(c => c.StartDate).Take(DiscoverLimit), userId, participants, db.Invites.IgnoreQueryFilters())
            .ToListAsync(ct);
    }

    /// <summary>Recommendation "Accept" on a Challenge suggestion: user must be a member, challenge must be public.</summary>
    public async Task<ChallengeDto> AddParticipantInternalAsync(Guid challengeId, Guid userId, string displayName, CancellationToken ct)
    {
        var challenge = await db.Challenges.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == challengeId, ct)
                        ?? throw new NotFoundException("Challenge not found.");
        if (!await db.Memberships.AnyAsync(m => m.CommunityId == challenge.CommunityId && m.UserId == userId, ct))
            throw new ForbiddenException("The user is not a member of this challenge's community.");
        if (challenge.Visibility == Visibility.Private)
            throw new ForbiddenException("This challenge is private.");
        if (await db.Participants.IgnoreQueryFilters().AnyAsync(p => p.ChallengeId == challengeId && p.UserId == userId, ct))
            throw new ConflictException("The user has already joined this challenge.");

        await AddParticipantAsync(challenge, userId, displayName, ct);

        var participants = db.Participants.IgnoreQueryFilters();
        return await Project(db.Challenges.IgnoreQueryFilters().Where(c => c.Id == challengeId), userId, participants,
                db.Invites.IgnoreQueryFilters())
            .FirstAsync(ct);
    }

    /// <summary>Challenges (of the active community) the user may see.</summary>
    private IQueryable<Challenge> VisibleTo(Guid userId) =>
        db.Challenges.Where(c =>
            c.Visibility == Visibility.Public
            || db.Participants.Any(p => p.ChallengeId == c.Id && p.UserId == userId)
            || db.Invites.Any(i => i.ChallengeId == c.Id && i.InviteeUserId == userId && i.Status == InviteStatus.Pending));

    private static IQueryable<ChallengeDto> Project(
        IQueryable<Challenge> challenges,
        Guid userId,
        IQueryable<ChallengeParticipant> participants,
        IQueryable<ChallengeInvite> invites) =>
        challenges.Select(c => new ChallengeDto(
            c.Id,
            c.CommunityId,
            c.Name,
            c.Description,
            c.Category,
            c.Visibility,
            c.StartDate,
            c.EndDate,
            c.TargetDays,
            c.CreatedByUserId,
            participants.Count(p => p.ChallengeId == c.Id),
            participants.Any(p => p.ChallengeId == c.Id && p.UserId == userId),
            invites.Where(i => i.ChallengeId == c.Id && i.InviteeUserId == userId && i.Status == InviteStatus.Pending)
                .Select(i => (Guid?)i.Id).FirstOrDefault()));

    private async Task AddParticipantAsync(Challenge challenge, Guid userId, string displayName, CancellationToken ct)
    {
        db.Participants.Add(NewParticipant(challenge, userId, displayName, clock.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("You have already joined this challenge.");
        }
        logger.LogInformation("ChallengeJoined {ChallengeId} by {UserId}", challenge.Id, userId);
        await PublishJoinedAsync(challenge, userId, displayName, ct);
    }

    private async Task<ChallengeInvite> FindMyPendingInviteAsync(Guid userId, Guid inviteId, CancellationToken ct)
    {
        var invite = await db.Invites.FirstOrDefaultAsync(i => i.Id == inviteId && i.InviteeUserId == userId, ct)
                     ?? throw new NotFoundException("Invite not found.");
        if (invite.Status != InviteStatus.Pending)
            throw new ConflictException($"This invite was already {invite.Status.ToString().ToLowerInvariant()}.");
        return invite;
    }

    private static ChallengeParticipant NewParticipant(Challenge challenge, Guid userId, string displayName, DateTimeOffset now) =>
        new() { ChallengeId = challenge.Id, CommunityId = challenge.CommunityId, UserId = userId, DisplayName = displayName, JoinedAt = now };

    private static InviteDto ToDto(ChallengeInvite i, string challengeName) =>
        new(i.Id, i.ChallengeId, challengeName, i.CommunityId, i.InviterUserId, i.InviterDisplayName,
            i.InviteeUserId, i.Status, i.CreatedAt, i.RespondedAt);

    private Task PublishJoinedAsync(Challenge c, Guid userId, string displayName, CancellationToken ct) =>
        events.PublishAsync(eventFactory.Create(
            EventTypes.ChallengeJoined,
            EventSources.Challenge,
            new ChallengeJoinedPayload(c.Id, c.Name, c.Category, displayName, c.StartDate, c.EndDate, c.TargetDays),
            userId,
            c.CommunityId), ct);
}
