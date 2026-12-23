using AdminFlow.Domain.Auditing;

namespace AdminFlow.Application.Auditing;

/// <summary>
/// The authenticated caller responsible for a mutation, resolved from the session
/// by the API layer. Never taken from a request body.
/// </summary>
public record AuditActor(Guid UserId, string Email);

/// <summary>
/// Raw audit log request. <see cref="Action"/> and <see cref="EntityType"/> are trimmed
/// by the service; blank values mean no filter.
/// </summary>
public sealed record AuditLogQuery(
    int Page = 1,
    int PageSize = 25,
    string? Action = null,
    string? EntityType = null);

public record AuditEntryDto(
    Guid Id,
    DateTime OccurredAtUtc,
    Guid ActorUserId,
    string ActorEmail,
    string Action,
    string EntityType,
    Guid EntityId,
    string Summary);

public sealed record AuditLogPageDto(
    IReadOnlyList<AuditEntryDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

/// <summary>Repository page: entities already filtered, ordered and sliced, plus the filtered count.</summary>
public sealed record AuditLogPage(IReadOnlyList<AuditEntry> Items, int TotalCount);

public enum AuditLogError
{
    None,
    Validation
}

public sealed record AuditLogResult<T>(T? Value, AuditLogError Error, IReadOnlyList<string> Messages)
{
    public bool Succeeded => Error == AuditLogError.None;

    public static AuditLogResult<T> Ok(T value) => new(value, AuditLogError.None, []);

    public static AuditLogResult<T> Fail(AuditLogError error, params string[] messages) =>
        new(default, error, messages);
}
