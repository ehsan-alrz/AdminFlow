namespace AdminFlow.Application.Auth;

public record LoginRequest(string Email, string Password);

public record CurrentUserDto(
    Guid Id,
    string Email,
    string FullName,
    Guid? DepartmentId,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

/// <summary>
/// Outcome of <see cref="IAuthService.LogoutAsync"/>. Only <see cref="Succeeded"/>
/// invalidates the session and clears the cookie; any other result leaves the auth cookie
/// untouched so the caller can retry.
/// </summary>
public enum LogoutResult
{
    /// <summary>The security stamp was rotated and the cookie scheme signed out.</summary>
    Succeeded,

    /// <summary>The account is missing or inactive; no rotation or sign-out occurred.</summary>
    UserNotFound,

    /// <summary>Identity failed to rotate the security stamp; no sign-out occurred.</summary>
    StampUpdateFailed
}

public interface IAuthService
{
    Task<CurrentUserDto?> LoginAsync(LoginRequest request, CancellationToken ct = default);

    /// <summary>
    /// Rotates the account's security stamp before signing out the current cookie. Identity's
    /// stamp is per user, so a successful logout invalidates every session for the account.
    /// </summary>
    Task<LogoutResult> LogoutAsync(Guid userId, CancellationToken ct = default);

    Task<CurrentUserDto?> GetCurrentUserAsync(Guid userId, CancellationToken ct = default);
}
