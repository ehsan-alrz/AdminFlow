namespace AdminFlow.Application.Auditing;

public interface IAuditLogService
{
    Task<IReadOnlyList<AuditEntryDto>> ListAsync(CancellationToken ct = default);
}
