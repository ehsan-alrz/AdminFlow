namespace AdminFlow.Application.Auditing;

public sealed class AuditLogService(IAuditRepository repository) : IAuditLogService
{
    public const int MaxPageSize = 100;

    public async Task<AuditLogResult<AuditLogPageDto>> ListAsync(
        AuditLogQuery query, CancellationToken ct = default)
    {
        var errors = new List<string>();
        if (query.Page < 1)
        {
            errors.Add("Page must be at least 1.");
        }

        if (query.PageSize < 1 || query.PageSize > MaxPageSize)
        {
            errors.Add($"Page size must be between 1 and {MaxPageSize}.");
        }

        if (errors.Count > 0)
        {
            return AuditLogResult<AuditLogPageDto>.Fail(
                AuditLogError.Validation, [.. errors]);
        }

        var normalized = query with
        {
            Action = NormalizeFilter(query.Action),
            EntityType = NormalizeFilter(query.EntityType)
        };

        var page = await repository.ListAsync(normalized, ct);
        var totalPages = page.TotalCount == 0
            ? 0
            : ((page.TotalCount - 1) / normalized.PageSize) + 1;

        var items = page.Items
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

        return AuditLogResult<AuditLogPageDto>.Ok(new AuditLogPageDto(
            items,
            normalized.Page,
            normalized.PageSize,
            page.TotalCount,
            totalPages));
    }

    private static string? NormalizeFilter(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
