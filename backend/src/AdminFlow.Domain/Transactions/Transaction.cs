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
}
