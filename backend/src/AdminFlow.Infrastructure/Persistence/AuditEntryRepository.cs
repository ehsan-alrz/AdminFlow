using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Persistence;

public sealed class AuditEntryRepository(AppDbContext context) : IAuditRepository
{
    public async Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken ct = default) =>
        await context.AuditEntries
            .AsNoTracking()
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .ToListAsync(ct);

    public async Task AddAsync(AuditEntry entry, CancellationToken ct = default)
    {
        context.AuditEntries.Add(entry);
        await context.SaveChangesAsync(ct);
    }
}
