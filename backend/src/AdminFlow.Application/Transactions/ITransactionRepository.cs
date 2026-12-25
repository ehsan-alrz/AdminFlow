using AdminFlow.Domain.Transactions;

namespace AdminFlow.Application.Transactions;

public interface ITransactionRepository
{
    void Add(Transaction transaction);

    void Update(Transaction transaction);

    void AddReview(TransactionReview review);

    Task<IReadOnlyList<TransactionReview>> GetReviewsAsync(
        Guid transactionId, CancellationToken ct = default);

    Task<IReadOnlyList<Transaction>> GetAsync(
        TransactionFilter filter, CancellationToken ct = default);

    Task<IReadOnlyList<Transaction>> GetInboxAsync(
        TransactionInboxFilter filter, CancellationToken ct = default);

    Task<Transaction?> FindAsync(Guid id, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
