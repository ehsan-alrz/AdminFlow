using AdminFlow.Domain.Authorization;
using AdminFlow.Domain.Transactions;

namespace AdminFlow.Application.Transactions;

public sealed class TransactionService(ITransactionRepository repository) : ITransactionService
{
    public async Task<TransactionResult<TransactionDto>> CreateAsync(
        CreateTransactionRequest request,
        TransactionRequester requester,
        CancellationToken ct = default)
    {
        var scope = RolePolicy.GetEffectiveScope(requester.Roles, Permissions.TransactionsCreate);

        if (scope is null)
        {
            return TransactionResult<TransactionDto>.Fail(
                TransactionError.Forbidden, "You are not allowed to create transactions.");
        }

        if (scope is not AccessScope.All && requester.DepartmentId is null)
        {
            return TransactionResult<TransactionDto>.Fail(
                TransactionError.Validation,
                "You must be assigned to a department before creating a transaction.");
        }

        Transaction transaction;
        try
        {
            transaction = Transaction.Create(
                request.Subject, request.Body, requester.UserId, requester.DepartmentId);
        }
        catch (ArgumentException ex)
        {
            return TransactionResult<TransactionDto>.Fail(TransactionError.Validation, ex.Message);
        }

        repository.Add(transaction);
        await repository.SaveChangesAsync(ct);

        return TransactionResult<TransactionDto>.Ok(Map(transaction));
    }

    private static TransactionDto Map(Transaction transaction) =>
        new(
            transaction.Id,
            transaction.Subject,
            transaction.Body,
            transaction.Status.ToString(),
            transaction.CreatedByUserId,
            transaction.DepartmentId,
            transaction.CreatedAtUtc);
}
