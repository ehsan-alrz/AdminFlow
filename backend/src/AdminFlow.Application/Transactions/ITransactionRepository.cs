using AdminFlow.Domain.Transactions;

namespace AdminFlow.Application.Transactions;

public interface ITransactionRepository
{
    void Add(Transaction transaction);

    void Update(Transaction transaction);

    Task<IReadOnlyList<Transaction>> GetAsync(
        TransactionFilter filter, CancellationToken ct = default);

    Task<Transaction?> FindAsync(Guid id, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
