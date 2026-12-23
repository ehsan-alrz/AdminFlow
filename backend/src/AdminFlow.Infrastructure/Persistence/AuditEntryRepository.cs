using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Persistence;

public sealed class AuditEntryRepository(AppDbContext context) : IAuditRepository
{
    public async Task<AuditLogPage> ListAsync(
        AuditLogQuery query, CancellationToken ct = default)
    {
        var source = context.AuditEntries.AsNoTracking();

        var action = NormalizeFilter(query.Action);
        if (action is not null)
        {
            // Lowercasing both sides keeps the exact match case-insensitive in every collation.
            var normalizedAction = action.ToLowerInvariant();
            source = source.Where(entry => entry.Action.ToLower() == normalizedAction);
        }

        var entityType = NormalizeFilter(query.EntityType);
        if (entityType is not null)
        {
            var normalizedEntityType = entityType.ToLowerInvariant();
            source = source.Where(entry => entry.EntityType.ToLower() == normalizedEntityType);
        }

        var totalCount = await source.CountAsync(ct);

        var skip = (long)(query.Page - 1) * query.PageSize;
        if (skip >= totalCount)
        {
            return new AuditLogPage([], totalCount);
        }

        var items = await source
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Skip((int)skip)
            .Take(query.PageSize)
            .ToListAsync(ct);

        return new AuditLogPage(items, totalCount);
    }

    public async Task AddAsync(AuditEntry entry, CancellationToken ct = default)
    {
        context.AuditEntries.Add(entry);
        await context.SaveChangesAsync(ct);
    }

    private static string? NormalizeFilter(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
