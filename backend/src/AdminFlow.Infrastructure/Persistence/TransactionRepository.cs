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

        // Only the workflow outcome is allowed to change; everything else in the
        // row (and the rowversion check) stays as loaded.
        entry.Property(t => t.Status).IsModified = true;
        entry.Property(t => t.CurrentStep).IsModified = true;
        entry.Property(t => t.UpdatedAtUtc).IsModified = true;
    }

    public void AddReview(TransactionReview review) => context.TransactionReviews.Add(review);

    public async Task<IReadOnlyList<TransactionReview>> GetReviewsAsync(
        Guid transactionId, CancellationToken ct = default) =>
        await context.TransactionReviews
            .AsNoTracking()
            .Where(review => review.TransactionId == transactionId)
            .OrderBy(review => review.ReviewedAtUtc)
            .ThenBy(review => review.Step)
            .ThenBy(review => review.Id)
            .ToListAsync(ct);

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

    public async Task<IReadOnlyList<Transaction>> GetInboxAsync(
        TransactionInboxFilter filter, CancellationToken ct = default) =>
        await BuildInboxQuery(filter).ToListAsync(ct);

    internal IQueryable<Transaction> BuildInboxQuery(TransactionInboxFilter filter)
    {
        var query = context.Transactions
            .AsNoTracking()
            .Where(transaction =>
                transaction.Status == TransactionStatus.Submitted &&
                transaction.CurrentStep == filter.Step);

        if (filter.DepartmentId is { } departmentId)
        {
            query = query.Where(transaction => transaction.DepartmentId == departmentId);
        }

        return query
            .OrderByDescending(transaction => transaction.CreatedAtUtc)
            .ThenBy(transaction => transaction.Id)
            .Take(ListLimit);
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
