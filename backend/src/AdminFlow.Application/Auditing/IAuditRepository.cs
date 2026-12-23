using AdminFlow.Domain.Auditing;

namespace AdminFlow.Application.Auditing;

public interface IAuditRepository
{
    Task<AuditLogPage> ListAsync(AuditLogQuery query, CancellationToken ct = default);

    Task AddAsync(AuditEntry entry, CancellationToken ct = default);
}
