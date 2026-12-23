using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Persistence;

public sealed class AuditEntryRepository(AppDbContext context) : IAuditRepository
{
    public async Task<AuditLogPage> ListAsync(
        AuditLogQuery query, CancellationToken ct = default)
    {
        var source = BuildFilteredQuery(query);

        var totalCount = await source.CountAsync(ct);

        var skip = CalculateSkip(query);
        if (skip >= totalCount)
        {
            return new AuditLogPage([], totalCount);
        }

        var items = await OrderAndPage(source, skip, query.PageSize).ToListAsync(ct);

        return new AuditLogPage(items, totalCount);
    }

    internal IQueryable<AuditEntry> BuildFilteredQuery(AuditLogQuery query)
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

        return source;
    }

    internal IQueryable<AuditEntry> BuildPagedQuery(AuditLogQuery query) =>
        OrderAndPage(BuildFilteredQuery(query), CalculateSkip(query), query.PageSize);

    public async Task AddAsync(AuditEntry entry, CancellationToken ct = default)
    {
        context.AuditEntries.Add(entry);
        await context.SaveChangesAsync(ct);
    }

    private static IQueryable<AuditEntry> OrderAndPage(
        IQueryable<AuditEntry> source, long skip, int pageSize) =>
        source
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Skip((int)skip)
            .Take(pageSize);

    private static long CalculateSkip(AuditLogQuery query) =>
        (long)(query.Page - 1) * query.PageSize;

    private static string? NormalizeFilter(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
