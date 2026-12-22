using AdminFlow.Application.Auth;
using AdminFlow.Domain.Authorization;
using Microsoft.AspNetCore.Identity;

namespace AdminFlow.Infrastructure.Identity;

public class AuthService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : IAuthService
{
    public async Task<CurrentUserDto?> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null || !user.IsActive) return null;

        var result = await signInManager.CheckPasswordSignInAsync(
            user, request.Password, lockoutOnFailure: true);
        if (!result.Succeeded) return null;

        await signInManager.SignInAsync(user, isPersistent: false);
        return await BuildDtoAsync(user);
    }

    /// <summary>
    /// Revokes every session for the account: Identity's security stamp is per user, so
    /// rotating it invalidates other devices before the current cookie is cleared.
    /// </summary>
    /// <remarks>
    /// The cancellation token is not observed because Identity's <c>UserManager</c> APIs do
    /// not accept one; revocation intentionally completes if the caller disconnects.
    /// </remarks>
    public async Task<LogoutResult> LogoutAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            return LogoutResult.UserNotFound;
        }

        var stampResult = await userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            return LogoutResult.StampUpdateFailed;
        }

        await signInManager.SignOutAsync();
        return LogoutResult.Succeeded;
    }

    public async Task<CurrentUserDto?> GetCurrentUserAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is null || !user.IsActive ? null : await BuildDtoAsync(user);
    }

    private async Task<CurrentUserDto> BuildDtoAsync(ApplicationUser user)
    {
        var roles = (await userManager.GetRolesAsync(user)).ToList();
        var permissions = roles
            .SelectMany(RolePolicy.GetPermissions)
            .Distinct()
            .ToList();

        return new CurrentUserDto(
            user.Id, user.Email ?? string.Empty, user.FullName,
            user.DepartmentId, roles, permissions);
    }
}
