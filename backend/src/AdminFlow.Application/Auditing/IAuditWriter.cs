namespace AdminFlow.Application.Auditing;

public interface IAuditWriter
{
    Task RecordAsync(
        AuditActor actor,
        string action,
        string entityType,
        Guid entityId,
        string summary,
        CancellationToken ct = default);
}
