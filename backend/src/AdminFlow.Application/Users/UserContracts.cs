namespace AdminFlow.Application.Users;

public record UserSummaryDto(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    Guid? DepartmentId,
    string? DepartmentName);

public record CreateUserRequest(
    string Email,
    string FullName,
    string Password,
    string Role,
    Guid? DepartmentId);

public enum UserError
{
    None,
    Validation,
    Conflict,
    Forbidden
}

public sealed record UserResult<T>(T? Value, UserError Error, IReadOnlyList<string> Messages)
{
    public bool Succeeded => Error == UserError.None;

    public static UserResult<T> Ok(T value) => new(value, UserError.None, []);

    public static UserResult<T> Fail(UserError error, params string[] messages) =>
        new(default, error, messages);
}

/// <summary>
/// Result of the Identity-backed create call; Identity failures (weak password, duplicate
/// user name) surface as messages so the Application layer never sees Identity types.
/// </summary>
public sealed record UserCreateOutcome(
    Guid Id,
    bool Succeeded,
    bool IsConflict,
    IReadOnlyList<string> Errors)
{
    public static UserCreateOutcome Ok(Guid id) => new(id, true, false, []);

    public static UserCreateOutcome Fail(params string[] errors) =>
        new(Guid.Empty, false, false, errors);

    public static UserCreateOutcome Conflict(params string[] errors) =>
        new(Guid.Empty, false, true, errors);
}
