using AdminFlow.Domain.Transactions;

namespace AdminFlow.Application.Transactions;

public record TransactionReviewDto(
    string Step,
    string Decision,
    Guid ReviewerUserId,
    DateTime ReviewedAtUtc,
    string? Comment);

public record TransactionDto(
    Guid Id,
    string Subject,
    string Body,
    string Status,
    Guid CreatedByUserId,
    Guid? DepartmentId,
    DateTime CreatedAtUtc,
    string? CurrentStep,
    string? AssignedRole,
    Guid? AssignedDepartmentId,
    IReadOnlyList<TransactionReviewDto> ReviewHistory);

/// <summary>
/// List projection: everything the list screen needs, without the full body
/// or review history.
/// </summary>
public record TransactionSummaryDto(
    Guid Id,
    string Subject,
    string Status,
    Guid CreatedByUserId,
    Guid? DepartmentId,
    DateTime CreatedAtUtc,
    string? CurrentStep,
    string? AssignedRole,
    Guid? AssignedDepartmentId);

public record CreateTransactionRequest(string Subject, string Body);

public record ReviewTransactionRequest(string? Comment);

/// <summary>
/// Visibility filter for transaction queries. A null value means "no restriction".
/// When both values are set, a row matches if it satisfies either of them
/// (a department-scoped caller also sees their own older records).
/// </summary>
public record TransactionFilter(Guid? CreatedByUserId, Guid? DepartmentId);

/// <summary>
/// Server-side inbox filter: only pending transactions currently assigned to a
/// specific workflow step (and department, for the department-manager step).
/// </summary>
public record TransactionInboxFilter(TransactionWorkflowStep Step, Guid? DepartmentId);

/// <summary>
/// The authenticated caller, resolved from the session by the API layer.
/// Scope and department are never taken from the request body.
/// </summary>
public record TransactionRequester(
    Guid UserId,
    Guid? DepartmentId,
    IReadOnlyCollection<string> Roles,
    string Email);

public enum TransactionError
{
    None,
    NotFound,
    Validation,
    Forbidden,
    Conflict
}

public sealed record TransactionResult<T>(T? Value, TransactionError Error, IReadOnlyList<string> Messages)
{
    public bool Succeeded => Error == TransactionError.None;

    public static TransactionResult<T> Ok(T value) => new(value, TransactionError.None, []);

    public static TransactionResult<T> Fail(TransactionError error, params string[] messages) =>
        new(default, error, messages);
}
