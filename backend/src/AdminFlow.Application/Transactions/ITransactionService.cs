namespace AdminFlow.Application.Transactions;

public interface ITransactionService
{
    Task<TransactionResult<TransactionDto>> CreateAsync(
        CreateTransactionRequest request,
        TransactionRequester requester,
        CancellationToken ct = default);
}
