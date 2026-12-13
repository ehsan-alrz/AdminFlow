namespace AdminFlow.Application.Departments;

public record DepartmentDto(Guid Id, string Name, string Code, bool IsActive);

public record CreateDepartmentRequest(string Name, string Code);

public record UpdateDepartmentRequest(string Name, string Code);

public enum DepartmentError
{
    None,
    NotFound,
    DuplicateCode,
    Validation
}

public sealed record DepartmentResult<T>(T? Value, DepartmentError Error, IReadOnlyList<string> Messages)
{
    public bool Succeeded => Error == DepartmentError.None;

    public static DepartmentResult<T> Ok(T value) => new(value, DepartmentError.None, []);

    public static DepartmentResult<T> Fail(DepartmentError error, params string[] messages) =>
        new(default, error, messages);
}
