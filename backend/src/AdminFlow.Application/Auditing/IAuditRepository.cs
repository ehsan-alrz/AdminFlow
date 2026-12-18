using AdminFlow.Domain.Auditing;

namespace AdminFlow.Application.Auditing;

public interface IAuditRepository
{
    Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken ct = default);

    Task AddAsync(AuditEntry entry, CancellationToken ct = default);
}
