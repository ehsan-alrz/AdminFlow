using AdminFlow.Application.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Identity;

public sealed class UserRepository(UserManager<ApplicationUser> userManager) : IUserRepository
{
    public async Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default)
    {
        var users = await userManager.Users
            .Include(user => user.Department)
            .OrderBy(user => user.FullName)
            .ThenBy(user => user.Email)
            .ToListAsync(ct);

        var summaries = new List<UserSummaryDto>(users.Count);

        foreach (var user in users)
        {
            var roles = await userManager.GetRolesAsync(user);

            summaries.Add(new UserSummaryDto(
                user.Id,
                user.Email ?? string.Empty,
                user.FullName,
                roles.FirstOrDefault() ?? string.Empty,
                user.DepartmentId,
                user.Department?.Name));
        }

        return summaries;
    }

    public async Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) =>
        await userManager.FindByEmailAsync(email) is not null;

    public async Task<UserCreateOutcome> CreateAsync(
        string email,
        string fullName,
        string password,
        string role,
        Guid? departmentId,
        CancellationToken ct = default)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = fullName,
            DepartmentId = departmentId,
            IsActive = true
        };

        var created = await userManager.CreateAsync(user, password);

        if (!created.Succeeded)
        {
            return UserCreateOutcome.Fail(
                created.Errors.Select(error => error.Description).ToArray());
        }

        var roleAssigned = await userManager.AddToRoleAsync(user, role);

        if (!roleAssigned.Succeeded)
        {
            // Do not leave a role-less account behind when the assignment fails.
            await userManager.DeleteAsync(user);

            return UserCreateOutcome.Fail(
                roleAssigned.Errors.Select(error => error.Description).ToArray());
        }

        return UserCreateOutcome.Ok(user.Id);
    }
}
