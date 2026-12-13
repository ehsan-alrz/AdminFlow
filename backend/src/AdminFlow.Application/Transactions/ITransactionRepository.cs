using AdminFlow.Domain.Transactions;

namespace AdminFlow.Application.Transactions;

public interface ITransactionRepository
{
    void Add(Transaction transaction);

    Task SaveChangesAsync(CancellationToken ct = default);
}
