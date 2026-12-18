using AdminFlow.Application.Auditing;
using AdminFlow.Application.Departments;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Authorization;

namespace AdminFlow.Application.Users;

public sealed class UserService(
    IUserRepository users,
    IDepartmentRepository departments,
    IAuditWriter audit) : IUserService
{
    public Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default) =>
        users.ListAsync(ct);

    public async Task<UserResult<UserSummaryDto>> CreateAsync(
        CreateUserRequest request, AuditActor actor, CancellationToken ct = default)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var password = request.Password ?? string.Empty;

        if (email.Length == 0 || fullName.Length == 0 || password.Length == 0)
        {
            return Validation("Email, full name and password are required.");
        }

        if (email.Length > 256)
        {
            return Validation("Email must be 256 characters or fewer.");
        }

        if (fullName.Length > 200)
        {
            return Validation("Full name must be 200 characters or fewer.");
        }

        var (departmentName, assignmentError) =
            await ValidateAssignmentAsync(request.Role, request.DepartmentId, ct);

        if (assignmentError is not null)
        {
            return Validation(assignmentError);
        }

        if (await users.EmailExistsAsync(email, ct))
        {
            return UserResult<UserSummaryDto>.Fail(
                UserError.Conflict, $"A user with email '{email}' already exists.");
        }

        var outcome = await users.CreateAsync(
            email, fullName, password, request.Role, request.DepartmentId, ct);

        if (outcome.IsConflict)
        {
            return UserResult<UserSummaryDto>.Fail(
                UserError.Conflict, outcome.Errors.ToArray());
        }

        if (!outcome.Succeeded)
        {
            return UserResult<UserSummaryDto>.Fail(
                UserError.Validation, outcome.Errors.ToArray());
        }

        await audit.RecordAsync(
            actor,
            AuditActions.UserCreated,
            AuditEntityTypes.User,
            outcome.Id,
            $"Created user '{email}' with role {request.Role}.",
            ct);

        return UserResult<UserSummaryDto>.Ok(new UserSummaryDto(
            outcome.Id, email, fullName, request.Role, request.DepartmentId, departmentName));
    }

    public async Task<UserResult<UserSummaryDto>> UpdateAsync(
        Guid id, UpdateUserRequest request, AuditActor actor, CancellationToken ct = default)
    {
        var existing = await users.FindAsync(id, ct);

        if (existing is null)
        {
            return NotFound();
        }

        var fullName = request.FullName?.Trim() ?? string.Empty;

        if (fullName.Length == 0)
        {
            return Validation("Full name is required.");
        }

        if (fullName.Length > 200)
        {
            return Validation("Full name must be 200 characters or fewer.");
        }

        var (departmentName, assignmentError) =
            await ValidateAssignmentAsync(request.Role, request.DepartmentId, ct);

        if (assignmentError is not null)
        {
            return Validation(assignmentError);
        }

        var outcome = await users.UpdateAsync(
            id, fullName, request.Role, request.DepartmentId, ct);

        if (outcome.NotFound)
        {
            return NotFound();
        }

        if (!outcome.Succeeded)
        {
            return Validation(outcome.Errors.ToArray());
        }

        var summary = $"Updated user '{existing.Email}' to '{fullName}' with role {request.Role}" +
                      (departmentName is null ? "." : $" in department '{departmentName}'.");

        await audit.RecordAsync(
            actor,
            AuditActions.UserUpdated,
            AuditEntityTypes.User,
            id,
            summary,
            ct);

        return UserResult<UserSummaryDto>.Ok(new UserSummaryDto(
            id,
            existing.Email,
            fullName,
            request.Role,
            request.DepartmentId,
            departmentName,
            existing.IsActive));
    }

    public async Task<UserResult<UserSummaryDto>> SetActiveAsync(
        Guid id, bool isActive, AuditActor actor, CancellationToken ct = default)
    {
        if (!isActive && id == actor.UserId)
        {
            return UserResult<UserSummaryDto>.Fail(
                UserError.Conflict, "You cannot deactivate your own account.");
        }

        var existing = await users.FindAsync(id, ct);

        if (existing is null)
        {
            return NotFound();
        }

        var outcome = await users.SetActiveAsync(id, isActive, ct);

        if (outcome.NotFound)
        {
            return NotFound();
        }

        if (!outcome.Succeeded)
        {
            return Validation(outcome.Errors.ToArray());
        }

        await audit.RecordAsync(
            actor,
            isActive ? AuditActions.UserActivated : AuditActions.UserDeactivated,
            AuditEntityTypes.User,
            id,
            $"{(isActive ? "Activated" : "Deactivated")} user '{existing.Email}'.",
            ct);

        return UserResult<UserSummaryDto>.Ok(existing with { IsActive = isActive });
    }

    private async Task<(string? DepartmentName, string? Error)> ValidateAssignmentAsync(
        string role, Guid? departmentId, CancellationToken ct)
    {
        if (!Roles.All.Contains(role))
        {
            return (null, $"Unknown role '{role}'.");
        }

        if (departmentId is { } id)
        {
            var department = await departments.FindAsync(id, ct);

            if (department is null)
            {
                return (null, "The selected department does not exist.");
            }

            if (!department.IsActive)
            {
                return (null, "The selected department is inactive.");
            }

            return (department.Name, null);
        }

        if (role is Roles.Employee or Roles.DepartmentManager)
        {
            return (null, $"The {role} role requires a department.");
        }

        return (null, null);
    }

    private static UserResult<UserSummaryDto> Validation(params string[] messages) =>
        UserResult<UserSummaryDto>.Fail(UserError.Validation, messages);

    private static UserResult<UserSummaryDto> NotFound() =>
        UserResult<UserSummaryDto>.Fail(UserError.NotFound, "User not found.");
}
