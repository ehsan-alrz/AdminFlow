namespace AdminFlow.Application.Transactions;

public record TransactionDto(
    Guid Id,
    string Subject,
    string Body,
    string Status,
    Guid CreatedByUserId,
    Guid? DepartmentId,
    DateTime CreatedAtUtc);

public record CreateTransactionRequest(string Subject, string Body);

/// <summary>
/// Visibility filter for transaction queries. Both values null means "no filter" (scope All).
/// </summary>
public record TransactionFilter(Guid? CreatedByUserId, Guid? DepartmentId);

/// <summary>
/// The authenticated caller, resolved from the session by the API layer.
/// Scope and department are never taken from the request body.
/// </summary>
public record TransactionRequester(
    Guid UserId,
    Guid? DepartmentId,
    IReadOnlyCollection<string> Roles);

public enum TransactionError
{
    None,
    NotFound,
    Validation,
    Forbidden
}

public sealed record TransactionResult<T>(T? Value, TransactionError Error, IReadOnlyList<string> Messages)
{
    public bool Succeeded => Error == TransactionError.None;

    public static TransactionResult<T> Ok(T value) => new(value, TransactionError.None, []);

    public static TransactionResult<T> Fail(TransactionError error, params string[] messages) =>
        new(default, error, messages);
}
