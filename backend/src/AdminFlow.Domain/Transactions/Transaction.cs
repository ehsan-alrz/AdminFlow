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
            DepartmentId = departmentId
        };
    }

    /// <summary>Moves a submitted transaction to <see cref="TransactionStatus.Approved"/>.</summary>
    public void Approve() => TransitionTo(TransactionStatus.Approved);

    /// <summary>Moves a submitted transaction to <see cref="TransactionStatus.Rejected"/>.</summary>
    public void Reject() => TransitionTo(TransactionStatus.Rejected);

    private void TransitionTo(TransactionStatus target)
    {
        if (Status != TransactionStatus.Submitted)
            throw new InvalidOperationException(
                $"Only submitted transactions can be reviewed; this one is already {Status}.");

        Status = target;
        Touch();
    }
}
