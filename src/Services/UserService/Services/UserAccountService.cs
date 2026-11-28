using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Errors;
using HabitLoop.UserService.Contracts;
using HabitLoop.UserService.Data;
using HabitLoop.UserService.Domain;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.UserService.Services;

public interface IUserAccountService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken ct);
    Task<UserProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct);
    Task<UserProfileDto> SetActiveCommunityAsync(Guid userId, Guid? communityId, CancellationToken ct);
    Task<InternalUserDto> GetInternalAsync(Guid userId, CancellationToken ct);
}

public sealed class UserAccountService(
    UsersDbContext db,
    ITokenService tokens,
    TimeProvider clock,
    ILogger<UserAccountService> logger) : IUserAccountService
{
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword("habitloop-dummy-password");

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        var timezone = string.IsNullOrWhiteSpace(request.Timezone) ? UserDefaults.Timezone : request.Timezone.Trim();

        var errors = new List<string>();
        if (!IsStrongEnough(request.Password))
            errors.Add("password: must contain at least one letter and one digit.");
        if (!IsValidTimezone(timezone))
            errors.Add($"timezone: '{timezone}' is not a valid IANA timezone (e.g. \"Asia/Kolkata\").");
        if (errors.Count > 0)
            throw new ValidationException("Validation failed.", errors);

        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("An account with this email already exists.");

        var now = clock.GetUtcNow();
        var user = new User
        {
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            DisplayName = request.DisplayName.Trim(),
            Timezone = timezone,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("An account with this email already exists.");
        }

        logger.LogInformation("UserRegistered {UserId}", user.Id);
        return CreateAuthResponse(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email, ct);

        var passwordOk = BCrypt.Net.BCrypt.Verify(request.Password, user?.PasswordHash ?? DummyHash);
        if (user is null || !passwordOk)
        {
            logger.LogWarning("LoginFailed {Reason} for {Email}", user is null ? "UnknownEmail" : "WrongPassword", email);
            throw new UnauthorizedException("Invalid email or password.");
        }

        logger.LogInformation("LoginSucceeded {UserId}", user.Id);
        return CreateAuthResponse(user);
    }

    public async Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken ct) =>
        ToProfile(await FindAsync(userId, tracking: false, ct));

    public async Task<UserProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct)
    {
        var timezone = request.Timezone.Trim();
        if (!IsValidTimezone(timezone))
            throw new ValidationException("Validation failed.",
                [$"timezone: '{timezone}' is not a valid IANA timezone (e.g. \"Asia/Kolkata\")."]);

        var user = await FindAsync(userId, tracking: true, ct);
        user.DisplayName = request.DisplayName.Trim();
        user.Timezone = timezone;
        user.Interests = request.Interests.Distinct().ToList();
        user.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return ToProfile(user);
    }

    public async Task<UserProfileDto> SetActiveCommunityAsync(Guid userId, Guid? communityId, CancellationToken ct)
    {
        var user = await FindAsync(userId, tracking: true, ct);
        user.LastActiveCommunityId = communityId;
        user.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return ToProfile(user);
    }

    public async Task<InternalUserDto> GetInternalAsync(Guid userId, CancellationToken ct)
    {
        var user = await FindAsync(userId, tracking: false, ct);
        return new InternalUserDto(user.Id, user.DisplayName, user.Timezone, user.Interests);
    }

    private async Task<User> FindAsync(Guid userId, bool tracking, CancellationToken ct)
    {
        var query = tracking ? db.Users : db.Users.AsNoTracking();
        return await query.FirstOrDefaultAsync(u => u.Id == userId, ct)
               ?? throw new NotFoundException("User not found.");
    }

    private AuthResponse CreateAuthResponse(User user)
    {
        var (token, expiresAt) = tokens.CreateToken(user);
        return new AuthResponse(token, expiresAt, ToProfile(user));
    }

    private static UserProfileDto ToProfile(User u) =>
        new(u.Id, u.Email, u.DisplayName, u.Timezone, u.Interests, u.LastActiveCommunityId, u.CreatedAt);

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static bool IsStrongEnough(string password) =>
        password.Any(char.IsLetter) && password.Any(char.IsDigit);

    /// <summary>Accepts IANA IDs only ("Asia/Kolkata", "UTC"), so it behaves the same on Windows and Linux.</summary>
    internal static bool IsValidTimezone(string timezone) =>
        (timezone == "UTC" || timezone.Contains('/')) && TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out _);
}
