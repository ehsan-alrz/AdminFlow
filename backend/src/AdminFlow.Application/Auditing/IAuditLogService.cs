namespace AdminFlow.Application.Auditing;

public interface IAuditLogService
{
    Task<AuditLogResult<AuditLogPageDto>> ListAsync(
        AuditLogQuery query, CancellationToken ct = default);
}
