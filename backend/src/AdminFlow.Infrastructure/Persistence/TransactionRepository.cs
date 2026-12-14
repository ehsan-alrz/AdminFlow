using AdminFlow.Application.Transactions;
using AdminFlow.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Persistence;

public sealed class TransactionRepository(AppDbContext context) : ITransactionRepository
{
    private const int ListLimit = 50;

    public void Add(Transaction transaction) => context.Transactions.Add(transaction);

    public void Update(Transaction transaction)
    {
        var entry = context.Entry(transaction);

        if (entry.State == EntityState.Detached)
        {
            entry.State = EntityState.Unchanged;
        }

        // Only the review outcome is allowed to change; everything else in the row
        // (and the rowversion check) stays as loaded.
        entry.Property(t => t.Status).IsModified = true;
        entry.Property(t => t.UpdatedAtUtc).IsModified = true;
    }

    public async Task<IReadOnlyList<Transaction>> GetAsync(
        TransactionFilter filter, CancellationToken ct = default)
    {
        var query = context.Transactions.AsNoTracking();

        if (filter.CreatedByUserId is { } creator)
        {
            if (filter.DepartmentId is { } department)
            {
                query = query.Where(transaction =>
                    transaction.CreatedByUserId == creator ||
                    transaction.DepartmentId == department);
            }
            else
            {
                query = query.Where(transaction => transaction.CreatedByUserId == creator);
            }
        }
        else if (filter.DepartmentId is { } department)
        {
            query = query.Where(transaction => transaction.DepartmentId == department);
        }

        return await query
            .OrderByDescending(transaction => transaction.CreatedAtUtc)
            .ThenBy(transaction => transaction.Id)
            .Take(ListLimit)
            .ToListAsync(ct);
    }

    public Task<Transaction?> FindAsync(Guid id, CancellationToken ct = default) =>
        context.Transactions
            .AsNoTracking()
            .SingleOrDefaultAsync(transaction => transaction.Id == id, ct);

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }
    }
}
