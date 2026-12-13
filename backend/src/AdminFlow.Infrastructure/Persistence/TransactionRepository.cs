using AdminFlow.Application.Transactions;
using AdminFlow.Domain.Transactions;

namespace AdminFlow.Infrastructure.Persistence;

public sealed class TransactionRepository(AppDbContext context) : ITransactionRepository
{
    public void Add(Transaction transaction) => context.Transactions.Add(transaction);

    public Task SaveChangesAsync(CancellationToken ct = default) => context.SaveChangesAsync(ct);
}
