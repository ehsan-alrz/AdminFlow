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
                user.Department?.Name,
                user.IsActive));
        }

        return summaries;
    }

    public async Task<UserSummaryDto?> FindAsync(Guid id, CancellationToken ct = default)
    {
        var user = await userManager.Users
            .Include(candidate => candidate.Department)
            .SingleOrDefaultAsync(candidate => candidate.Id == id, ct);

        if (user is null)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);

        return new UserSummaryDto(
            user.Id,
            user.Email ?? string.Empty,
            user.FullName,
            roles.FirstOrDefault() ?? string.Empty,
            user.DepartmentId,
            user.Department?.Name,
            user.IsActive);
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

        IdentityResult created;

        try
        {
            created = await userManager.CreateAsync(user, password);
        }
        catch (DbUpdateException)
        {
            // Another admin created the same account between the pre-check and this
            // insert; the unique index rejected it. Report a conflict, not a 500.
            if (await userManager.FindByEmailAsync(email) is not null)
            {
                return UserCreateOutcome.Conflict(
                    $"A user with email '{email}' already exists.");
            }

            throw;
        }

        if (!created.Succeeded)
        {
            var messages = created.Errors.Select(error => error.Description).ToArray();

            return created.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName")
                ? UserCreateOutcome.Conflict(messages)
                : UserCreateOutcome.Fail(messages);
        }

        IdentityResult roleAssigned;

        try
        {
            roleAssigned = await userManager.AddToRoleAsync(user, role);
        }
        catch (InvalidOperationException ex)
        {
            // The store throws when the role is missing instead of returning a result.
            await userManager.DeleteAsync(user);
            return UserCreateOutcome.Fail(ex.Message);
        }

        if (!roleAssigned.Succeeded)
        {
            // Do not leave a role-less account behind when the assignment fails.
            await userManager.DeleteAsync(user);

            return UserCreateOutcome.Fail(
                roleAssigned.Errors.Select(error => error.Description).ToArray());
        }

        return UserCreateOutcome.Ok(user.Id);
    }

    public async Task<UserUpdateOutcome> UpdateAsync(
        Guid id,
        string fullName,
        string role,
        Guid? departmentId,
        CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return UserUpdateOutcome.Missing();
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        var roleChanged = currentRoles.Count != 1 ||
                          !string.Equals(currentRoles[0], role, StringComparison.Ordinal);

        if (roleChanged)
        {
            // Persist the rotated stamp before touching role rows: role writes save
            // independently, so a partial failure must never leave the old cookie valid.
            user.SecurityStamp = Guid.NewGuid().ToString();
            var stampUpdated = await userManager.UpdateAsync(user);

            if (!stampUpdated.Succeeded)
            {
                return UserUpdateOutcome.Fail(
                    stampUpdated.Errors.Select(error => error.Description).ToArray());
            }

            if (!currentRoles.Contains(role, StringComparer.Ordinal))
            {
                IdentityResult added;

                try
                {
                    added = await userManager.AddToRoleAsync(user, role);
                }
                catch (InvalidOperationException ex)
                {
                    return UserUpdateOutcome.Fail(ex.Message);
                }
                catch (DbUpdateException)
                {
                    return UserUpdateOutcome.Fail(
                        "The user's role could not be updated. Reload and try again.");
                }

                if (!added.Succeeded)
                {
                    return UserUpdateOutcome.Fail(
                        added.Errors.Select(error => error.Description).ToArray());
                }
            }

            foreach (var staleRole in currentRoles
                         .Where(existing => !string.Equals(existing, role, StringComparison.Ordinal))
                         .ToList())
            {
                IdentityResult removed;

                try
                {
                    removed = await userManager.RemoveFromRoleAsync(user, staleRole);
                }
                catch (DbUpdateException)
                {
                    return UserUpdateOutcome.Fail(
                        "The user's role could not be updated. Reload and try again.");
                }

                if (!removed.Succeeded)
                {
                    return UserUpdateOutcome.Fail(
                        removed.Errors.Select(error => error.Description).ToArray());
                }
            }
        }

        user.FullName = fullName;
        user.DepartmentId = departmentId;

        IdentityResult updated;

        try
        {
            updated = await userManager.UpdateAsync(user);
        }
        catch (DbUpdateException)
        {
            return UserUpdateOutcome.Fail(
                "The user could not be updated. Reload and try again.");
        }

        if (!updated.Succeeded)
        {
            return UserUpdateOutcome.Fail(
                updated.Errors.Select(error => error.Description).ToArray());
        }

        return UserUpdateOutcome.Ok();
    }

    public async Task<UserUpdateOutcome> SetActiveAsync(
        Guid id, bool isActive, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return UserUpdateOutcome.Missing();
        }

        if (user.IsActive != isActive)
        {
            user.IsActive = isActive;
            // An existing cookie must not come back to life if the account is reactivated.
            user.SecurityStamp = Guid.NewGuid().ToString();
        }

        var updated = await userManager.UpdateAsync(user);

        if (!updated.Succeeded)
        {
            return UserUpdateOutcome.Fail(
                updated.Errors.Select(error => error.Description).ToArray());
        }

        return UserUpdateOutcome.Ok();
    }
}
