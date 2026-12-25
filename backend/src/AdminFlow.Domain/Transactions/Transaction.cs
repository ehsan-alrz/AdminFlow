using AdminFlow.Domain.Common;

namespace AdminFlow.Domain.Transactions;

public class Transaction : Entity
{
    public const int SubjectMaxLength = 200;
    public const int BodyMaxLength = 4000;

    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public TransactionStatus Status { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public Guid? DepartmentId { get; private set; }

    /// <summary>
    /// The fixed approval step currently awaiting a reviewer, or null once the
    /// transaction is approved or rejected.
    /// </summary>
    public TransactionWorkflowStep? CurrentStep { get; private set; }

    /// <summary>Database rowversion, used as the optimistic concurrency token.</summary>
    public byte[] RowVersion { get; private set; } = [];

    private Transaction() { }

    public static Transaction Create(
        string subject, string body, Guid createdByUserId, Guid? departmentId)
    {
        if (string.IsNullOrWhiteSpace(subject))
            throw new ArgumentException("Transaction subject is required.", nameof(subject));

        if (subject.Trim().Length > SubjectMaxLength)
            throw new ArgumentException(
                $"Transaction subject must be {SubjectMaxLength} characters or fewer.", nameof(subject));

        if (string.IsNullOrWhiteSpace(body))
            throw new ArgumentException("Transaction body is required.", nameof(body));

        if (body.Trim().Length > BodyMaxLength)
            throw new ArgumentException(
                $"Transaction body must be {BodyMaxLength} characters or fewer.", nameof(body));

        if (createdByUserId == Guid.Empty)
            throw new ArgumentException("Transaction creator is required.", nameof(createdByUserId));

        return new Transaction
        {
            Subject = subject.Trim(),
            Body = body.Trim(),
            Status = TransactionStatus.Submitted,
            CreatedByUserId = createdByUserId,
            DepartmentId = departmentId,
            CurrentStep = departmentId is null
                ? TransactionWorkflowStep.SystemAdminApproval
                : TransactionWorkflowStep.DepartmentManagerReview
        };
    }

    /// <summary>
    /// Approves the current workflow step. The department-manager step advances a
    /// submitted transaction to the system-admin step; approving the system-admin
    /// step marks the transaction <see cref="TransactionStatus.Approved"/>.
    /// </summary>
    public TransactionReview Approve(Guid reviewerUserId, string? comment = null)
    {
        var review = RecordDecision(
            reviewerUserId, TransactionReviewDecision.Approved, comment);

        if (CurrentStep == TransactionWorkflowStep.DepartmentManagerReview)
        {
            CurrentStep = TransactionWorkflowStep.SystemAdminApproval;
        }
        else
        {
            Status = TransactionStatus.Approved;
            CurrentStep = null;
        }

        Touch();
        return review;
    }

    /// <summary>
    /// Rejects the transaction at its current step, ending the workflow.
    /// </summary>
    public TransactionReview Reject(Guid reviewerUserId, string? comment = null)
    {
        var review = RecordDecision(
            reviewerUserId, TransactionReviewDecision.Rejected, comment);

        Status = TransactionStatus.Rejected;
        CurrentStep = null;
        Touch();
        return review;
    }

    private TransactionReview RecordDecision(
        Guid reviewerUserId, TransactionReviewDecision decision, string? comment)
    {
        if (Status != TransactionStatus.Submitted)
            throw new InvalidOperationException(
                $"Only submitted transactions can be reviewed; this one is already {Status}.");

        if (CurrentStep is not { } step)
            throw new InvalidOperationException(
                "Submitted transaction has no current workflow step.");

        return TransactionReview.Create(
            Id, step, decision, reviewerUserId, comment: comment);
    }
}
