using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Authorization;
using AdminFlow.Domain.Transactions;

namespace AdminFlow.Application.Transactions;

public sealed class TransactionService(
    ITransactionRepository repository,
    IAuditWriter audit) : ITransactionService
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
        await audit.RecordAsync(
            new AuditActor(requester.UserId, requester.Email),
            AuditActions.TransactionCreated,
            AuditEntityTypes.Transaction,
            transaction.Id,
            $"Created transaction '{transaction.Subject}'.",
            ct);

        return TransactionResult<TransactionDto>.Ok(Map(transaction, []));
    }

    public async Task<TransactionResult<TransactionDto>> SetStatusAsync(
        Guid id,
        bool approve,
        TransactionRequester requester,
        string? comment = null,
        CancellationToken ct = default)
    {
        var scope = RolePolicy.GetEffectiveScope(requester.Roles, Permissions.TransactionsApprove);

        if (scope is null)
        {
            return TransactionResult<TransactionDto>.Fail(
                TransactionError.Forbidden, "You are not allowed to review transactions.");
        }

        var transaction = await repository.FindAsync(id, ct);

        if (transaction is null || !IsVisible(transaction, requester, scope.Value))
        {
            return TransactionResult<TransactionDto>.Fail(
                TransactionError.NotFound, "Transaction not found.");
        }

        if (transaction.Status != TransactionStatus.Submitted)
        {
            return TransactionResult<TransactionDto>.Fail(
                TransactionError.Conflict,
                $"Only submitted transactions can be reviewed; this one is already {transaction.Status}.");
        }

        if (transaction.CurrentStep is not { } step ||
            !IsAssignedToStep(step, transaction, requester, scope.Value))
        {
            return TransactionResult<TransactionDto>.Fail(
                TransactionError.Forbidden,
                "You are not assigned to review this transaction at its current step.");
        }

        TransactionReview review;
        try
        {
            review = approve
                ? transaction.Approve(requester.UserId, comment)
                : transaction.Reject(requester.UserId, comment);
        }
        catch (ArgumentException ex)
        {
            return TransactionResult<TransactionDto>.Fail(TransactionError.Validation, ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return TransactionResult<TransactionDto>.Fail(TransactionError.Conflict, ex.Message);
        }

        repository.Update(transaction);
        repository.AddReview(review);

        try
        {
            await repository.SaveChangesAsync(ct);
        }
        catch (ConcurrencyConflictException ex)
        {
            return TransactionResult<TransactionDto>.Fail(TransactionError.Conflict, ex.Message);
        }

        var isIntermediateApproval =
            approve && transaction.Status == TransactionStatus.Submitted;
        var action = isIntermediateApproval
            ? AuditActions.TransactionStepApproved
            : approve ? AuditActions.TransactionApproved : AuditActions.TransactionRejected;
        var summary = isIntermediateApproval
            ? $"Approved {review.Step} step for transaction '{transaction.Subject}'."
            : $"{(approve ? "Approved" : "Rejected")} transaction '{transaction.Subject}'.";

        await audit.RecordAsync(
            new AuditActor(requester.UserId, requester.Email),
            action,
            AuditEntityTypes.Transaction,
            transaction.Id,
            summary,
            ct);

        var history = await repository.GetReviewsAsync(transaction.Id, ct);
        return TransactionResult<TransactionDto>.Ok(Map(transaction, history));
    }

    public async Task<TransactionResult<IReadOnlyList<TransactionSummaryDto>>> GetVisibleAsync(
        TransactionRequester requester,
        CancellationToken ct = default)
    {
        var scope = RolePolicy.GetEffectiveScope(requester.Roles, Permissions.TransactionsRead);

        if (scope is null)
        {
            return TransactionResult<IReadOnlyList<TransactionSummaryDto>>.Fail(
                TransactionError.Forbidden, "You are not allowed to read transactions.");
        }

        var filter = scope.Value switch
        {
            AccessScope.Own => new TransactionFilter(requester.UserId, null),
            AccessScope.Department => new TransactionFilter(requester.UserId, requester.DepartmentId),
            AccessScope.All => new TransactionFilter(null, null),
            _ => throw new InvalidOperationException($"Unsupported access scope '{scope}'.")
        };

        var transactions = await repository.GetAsync(filter, ct);

        return TransactionResult<IReadOnlyList<TransactionSummaryDto>>.Ok(
            transactions.Select(MapSummary).ToList());
    }

    public async Task<TransactionResult<IReadOnlyList<TransactionSummaryDto>>> GetInboxAsync(
        TransactionRequester requester,
        CancellationToken ct = default)
    {
        var scope = RolePolicy.GetEffectiveScope(requester.Roles, Permissions.TransactionsApprove);

        if (scope is null)
        {
            return TransactionResult<IReadOnlyList<TransactionSummaryDto>>.Fail(
                TransactionError.Forbidden, "You are not allowed to review transactions.");
        }

        TransactionInboxFilter filter;
        switch (scope.Value)
        {
            case AccessScope.All:
                filter = new TransactionInboxFilter(
                    TransactionWorkflowStep.SystemAdminApproval, null);
                break;
            case AccessScope.Department when requester.DepartmentId is { } departmentId:
                filter = new TransactionInboxFilter(
                    TransactionWorkflowStep.DepartmentManagerReview, departmentId);
                break;
            default:
                return TransactionResult<IReadOnlyList<TransactionSummaryDto>>.Ok([]);
        }

        var transactions = await repository.GetInboxAsync(filter, ct);

        return TransactionResult<IReadOnlyList<TransactionSummaryDto>>.Ok(
            transactions.Select(MapSummary).ToList());
    }

    public async Task<TransactionResult<TransactionDto>> GetByIdAsync(
        Guid id,
        TransactionRequester requester,
        CancellationToken ct = default)
    {
        var scope = RolePolicy.GetEffectiveScope(requester.Roles, Permissions.TransactionsRead);

        if (scope is null)
        {
            return TransactionResult<TransactionDto>.Fail(
                TransactionError.Forbidden, "You are not allowed to read transactions.");
        }

        var transaction = await repository.FindAsync(id, ct);

        if (transaction is null || !IsVisible(transaction, requester, scope.Value))
        {
            return TransactionResult<TransactionDto>.Fail(
                TransactionError.NotFound, "Transaction not found.");
        }

        var history = await repository.GetReviewsAsync(transaction.Id, ct);
        return TransactionResult<TransactionDto>.Ok(Map(transaction, history));
    }

    private static bool IsVisible(
        Transaction transaction, TransactionRequester requester, AccessScope scope) =>
        scope switch
        {
            AccessScope.All => true,
            AccessScope.Department =>
                (requester.DepartmentId is { } departmentId &&
                 transaction.DepartmentId == departmentId) ||
                transaction.CreatedByUserId == requester.UserId,
            AccessScope.Own => transaction.CreatedByUserId == requester.UserId,
            _ => throw new InvalidOperationException($"Unsupported access scope '{scope}'.")
        };

    private static bool IsAssignedToStep(
        TransactionWorkflowStep step,
        Transaction transaction,
        TransactionRequester requester,
        AccessScope scope) =>
        step switch
        {
            TransactionWorkflowStep.DepartmentManagerReview =>
                scope == AccessScope.Department &&
                requester.DepartmentId is { } departmentId &&
                transaction.DepartmentId == departmentId,
            TransactionWorkflowStep.SystemAdminApproval => scope == AccessScope.All,
            _ => throw new InvalidOperationException($"Unsupported workflow step '{step}'.")
        };

    private static (string? Step, string? Role, Guid? DepartmentId) DescribeCurrentStep(
        Transaction transaction)
    {
        if (transaction.Status != TransactionStatus.Submitted ||
            transaction.CurrentStep is not { } step)
        {
            return (null, null, null);
        }

        return step switch
        {
            TransactionWorkflowStep.DepartmentManagerReview =>
                (step.ToString(), Roles.DepartmentManager, transaction.DepartmentId),
            TransactionWorkflowStep.SystemAdminApproval =>
                (step.ToString(), Roles.SystemAdmin, null),
            _ => throw new InvalidOperationException($"Unsupported workflow step '{step}'.")
        };
    }

    private static TransactionDto Map(
        Transaction transaction, IReadOnlyList<TransactionReview> reviews)
    {
        var (currentStep, assignedRole, assignedDepartmentId) =
            DescribeCurrentStep(transaction);

        return new(
            transaction.Id,
            transaction.Subject,
            transaction.Body,
            transaction.Status.ToString(),
            transaction.CreatedByUserId,
            transaction.DepartmentId,
            AsUtc(transaction.CreatedAtUtc),
            currentStep,
            assignedRole,
            assignedDepartmentId,
            reviews.Select(MapReview).ToList());
    }

    private static TransactionSummaryDto MapSummary(Transaction transaction)
    {
        var (currentStep, assignedRole, assignedDepartmentId) =
            DescribeCurrentStep(transaction);

        return new(
            transaction.Id,
            transaction.Subject,
            transaction.Status.ToString(),
            transaction.CreatedByUserId,
            transaction.DepartmentId,
            AsUtc(transaction.CreatedAtUtc),
            currentStep,
            assignedRole,
            assignedDepartmentId);
    }

    private static TransactionReviewDto MapReview(TransactionReview review) =>
        new(
            review.Step.ToString(),
            review.Decision.ToString(),
            review.ReviewerUserId,
            AsUtc(review.ReviewedAtUtc),
            review.Comment);

    /// <summary>
    /// EF materializes UTC <c>datetime2</c> values with <see cref="DateTimeKind.Unspecified"/>.
    /// Normalize at the boundary so every payload carries a "Z" timestamp.
    /// </summary>
    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
