namespace AdminFlow.Application.Auth;

public record LoginRequest(string Email, string Password);

public record CurrentUserDto(
    Guid Id,
    string Email,
    string FullName,
    Guid? DepartmentId,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

public interface IAuthService
{
    Task<CurrentUserDto?> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task LogoutAsync();
    Task<CurrentUserDto?> GetCurrentUserAsync(Guid userId, CancellationToken ct = default);
}
