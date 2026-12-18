namespace AdminFlow.Application.Auditing;

/// <summary>
/// The authenticated caller responsible for a mutation, resolved from the session
/// by the API layer. Never taken from a request body.
/// </summary>
public record AuditActor(Guid UserId, string Email);

public record AuditEntryDto(
    Guid Id,
    DateTime OccurredAtUtc,
    Guid ActorUserId,
    string ActorEmail,
    string Action,
    string EntityType,
    Guid EntityId,
    string Summary);
