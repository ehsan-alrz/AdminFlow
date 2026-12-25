namespace AdminFlow.Domain.Transactions;

/// <summary>
/// One append-only approval decision recorded against a transaction step.
/// </summary>
public sealed class TransactionReview
{
    public const int StepMaxLength = 40;
    public const int DecisionMaxLength = 20;
    public const int CommentMaxLength = 1000;

    public Guid Id { get; private set; }
    public Guid TransactionId { get; private set; }
    public TransactionWorkflowStep Step { get; private set; }
    public TransactionReviewDecision Decision { get; private set; }
    public Guid ReviewerUserId { get; private set; }
    public DateTime ReviewedAtUtc { get; private set; }
    public string? Comment { get; private set; }

    private TransactionReview() { }

    public static TransactionReview Create(
        Guid transactionId,
        TransactionWorkflowStep step,
        TransactionReviewDecision decision,
        Guid reviewerUserId,
        DateTime? reviewedAtUtc = null,
        string? comment = null)
    {
        if (transactionId == Guid.Empty)
            throw new ArgumentException(
                "Transaction review must belong to a transaction.", nameof(transactionId));

        if (!Enum.IsDefined(step))
            throw new ArgumentException(
                "Transaction review step is invalid.", nameof(step));

        if (!Enum.IsDefined(decision))
            throw new ArgumentException(
                "Transaction review decision is invalid.", nameof(decision));

        if (reviewerUserId == Guid.Empty)
            throw new ArgumentException(
                "Transaction review reviewer is required.", nameof(reviewerUserId));

        var reviewedAt = reviewedAtUtc ?? DateTime.UtcNow;

        if (reviewedAt.Kind != DateTimeKind.Utc)
            throw new ArgumentException(
                "Transaction review timestamp must be UTC.", nameof(reviewedAtUtc));

        var normalizedComment = NormalizeComment(comment);

        return new TransactionReview
        {
            Id = Guid.NewGuid(),
            TransactionId = transactionId,
            Step = step,
            Decision = decision,
            ReviewerUserId = reviewerUserId,
            ReviewedAtUtc = reviewedAt,
            Comment = normalizedComment
        };
    }

    private static string? NormalizeComment(string? comment)
    {
        if (string.IsNullOrWhiteSpace(comment))
            return null;

        var trimmed = comment.Trim();

        if (trimmed.Length > CommentMaxLength)
            throw new ArgumentException(
                $"Transaction review comment must be {CommentMaxLength} characters or fewer.",
                nameof(comment));

        return trimmed;
    }
}
