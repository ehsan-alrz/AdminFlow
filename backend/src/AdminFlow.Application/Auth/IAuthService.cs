namespace AdminFlow.Application.Auth;

public record LoginRequest(string Email, string Password);

public record CurrentUserDto(
    Guid Id,
    string Email,
    string FullName,
    Guid? DepartmentId,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

public enum LogoutResult
{
    Succeeded,
    UserNotFound,
    StampUpdateFailed
}

public interface IAuthService
{
    Task<CurrentUserDto?> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<LogoutResult> LogoutAsync(Guid userId, CancellationToken ct = default);
    Task<CurrentUserDto?> GetCurrentUserAsync(Guid userId, CancellationToken ct = default);
}
