using AdminFlow.Domain.Auditing;

namespace AdminFlow.Application.Auditing;

public sealed class AuditWriter(IAuditRepository repository) : IAuditWriter
{
    public Task RecordAsync(
        AuditActor actor,
        string action,
        string entityType,
        Guid entityId,
        string summary,
        CancellationToken ct = default)
    {
        var entry = AuditEntry.Create(
            actor.UserId, actor.Email, action, entityType, entityId, summary);

        return repository.AddAsync(entry, ct);
    }
}
