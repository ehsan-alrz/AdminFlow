namespace AdminFlow.Application.Auditing;

public sealed class AuditLogService(IAuditRepository repository) : IAuditLogService
{
    public async Task<IReadOnlyList<AuditEntryDto>> ListAsync(CancellationToken ct = default)
    {
        var entries = await repository.ListAsync(ct);

        return entries
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Select(entry => new AuditEntryDto(
                entry.Id,
                AsUtc(entry.OccurredAtUtc),
                entry.ActorUserId,
                entry.ActorEmail,
                entry.Action,
                entry.EntityType,
                entry.EntityId,
                entry.Summary))
            .ToList();
    }

    /// <summary>
    /// EF materializes UTC <c>datetime2</c> values with <see cref="DateTimeKind.Unspecified"/>.
    /// Normalize at the boundary so every payload carries a "Z" timestamp.
    /// </summary>
    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
