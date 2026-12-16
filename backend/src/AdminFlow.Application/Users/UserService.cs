using AdminFlow.Application.Departments;
using AdminFlow.Domain.Authorization;

namespace AdminFlow.Application.Users;

public sealed class UserService(
    IUserRepository users,
    IDepartmentRepository departments) : IUserService
{
    public Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default) =>
        users.ListAsync(ct);

    public async Task<UserResult<UserSummaryDto>> CreateAsync(
        CreateUserRequest request, CancellationToken ct = default)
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

        if (!Roles.All.Contains(request.Role))
        {
            return Validation($"Unknown role '{request.Role}'.");
        }

        string? departmentName = null;

        if (request.DepartmentId is { } departmentId)
        {
            var department = await departments.FindAsync(departmentId, ct);

            if (department is null)
            {
                return Validation("The selected department does not exist.");
            }

            if (!department.IsActive)
            {
                return Validation("The selected department is inactive.");
            }

            departmentName = department.Name;
        }
        else if (request.Role is Roles.Employee or Roles.DepartmentManager)
        {
            return Validation($"The {request.Role} role requires a department.");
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

        return UserResult<UserSummaryDto>.Ok(new UserSummaryDto(
            outcome.Id, email, fullName, request.Role, request.DepartmentId, departmentName));
    }

    private static UserResult<UserSummaryDto> Validation(params string[] messages) =>
        UserResult<UserSummaryDto>.Fail(UserError.Validation, messages);
}
