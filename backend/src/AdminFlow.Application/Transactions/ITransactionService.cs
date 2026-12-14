namespace AdminFlow.Application.Transactions;

public interface ITransactionService
{
    Task<TransactionResult<TransactionDto>> CreateAsync(
        CreateTransactionRequest request,
        TransactionRequester requester,
        CancellationToken ct = default);

    Task<TransactionResult<IReadOnlyList<TransactionSummaryDto>>> GetVisibleAsync(
        TransactionRequester requester,
        CancellationToken ct = default);

    Task<TransactionResult<TransactionDto>> GetByIdAsync(
        Guid id,
        TransactionRequester requester,
        CancellationToken ct = default);
}
