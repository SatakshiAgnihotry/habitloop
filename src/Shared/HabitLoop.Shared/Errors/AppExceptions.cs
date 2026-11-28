using System.Net;

namespace HabitLoop.Shared.Errors;

/// <summary>
/// Base class for expected errors. The exception middleware turns these into an
/// <see cref="Api.ApiResponse{T}"/> with the matching HTTP status code.
/// Throw these from services instead of returning error codes by hand.
/// </summary>
public abstract class AppException(string message, HttpStatusCode statusCode, IEnumerable<string>? errors = null)
    : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
    public IReadOnlyList<string>? Errors { get; } = errors?.ToList();
}

/// <summary>400: the request is invalid (business validation).</summary>
public sealed class ValidationException(string message, IEnumerable<string>? errors = null)
    : AppException(message, HttpStatusCode.BadRequest, errors);

/// <summary>401: not logged in, bad credentials or invalid token.</summary>
public sealed class UnauthorizedException(string message = "Authentication is required.")
    : AppException(message, HttpStatusCode.Unauthorized);

/// <summary>403: logged in, but not allowed (e.g. not a member of the community).</summary>
public sealed class ForbiddenException(string message = "You do not have access to this resource.")
    : AppException(message, HttpStatusCode.Forbidden);

/// <summary>404: the resource does not exist (or is not visible to this user).</summary>
public sealed class NotFoundException(string message)
    : AppException(message, HttpStatusCode.NotFound);

/// <summary>409: conflicts with existing data (e.g. email already registered).</summary>
public sealed class ConflictException(string message)
    : AppException(message, HttpStatusCode.Conflict);
