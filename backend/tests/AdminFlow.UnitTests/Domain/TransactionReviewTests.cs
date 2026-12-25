using AdminFlow.Domain.Transactions;

namespace AdminFlow.UnitTests.Domain;

public class TransactionReviewTests
{
    [Fact]
    public void Create_WithValidData_StoresDecisionApproverAndUtcTimestamp()
    {
        var transactionId = Guid.NewGuid();
        var reviewerId = Guid.NewGuid();
        var timestamp = new DateTime(2026, 12, 23, 12, 30, 0, DateTimeKind.Utc);

        var review = TransactionReview.Create(
            transactionId,
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Approved,
            reviewerId,
            timestamp);

        Assert.NotEqual(Guid.Empty, review.Id);
        Assert.Equal(transactionId, review.TransactionId);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, review.Step);
        Assert.Equal(TransactionReviewDecision.Approved, review.Decision);
        Assert.Equal(reviewerId, review.ReviewerUserId);
        Assert.Equal(timestamp, review.ReviewedAtUtc);
    }

    [Fact]
    public void Create_DefaultsTimestampToUtcNow()
    {
        var review = TransactionReview.Create(
            Guid.NewGuid(),
            TransactionWorkflowStep.SystemAdminApproval,
            TransactionReviewDecision.Rejected,
            Guid.NewGuid());

        Assert.Equal(DateTimeKind.Utc, review.ReviewedAtUtc.Kind);
        Assert.True(review.ReviewedAtUtc > DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public void Create_WithEmptyTransaction_Throws()
    {
        Assert.Throws<ArgumentException>(() => TransactionReview.Create(
            Guid.Empty,
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Approved,
            Guid.NewGuid()));
    }

    [Fact]
    public void Create_WithEmptyReviewer_Throws()
    {
        Assert.Throws<ArgumentException>(() => TransactionReview.Create(
            Guid.NewGuid(),
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Approved,
            Guid.Empty));
    }

    [Fact]
    public void Create_WithUndefinedStep_Throws()
    {
        Assert.Throws<ArgumentException>(() => TransactionReview.Create(
            Guid.NewGuid(),
            (TransactionWorkflowStep)999,
            TransactionReviewDecision.Approved,
            Guid.NewGuid()));
    }

    [Fact]
    public void Create_WithUndefinedDecision_Throws()
    {
        Assert.Throws<ArgumentException>(() => TransactionReview.Create(
            Guid.NewGuid(),
            TransactionWorkflowStep.DepartmentManagerReview,
            (TransactionReviewDecision)999,
            Guid.NewGuid()));
    }

    [Fact]
    public void Create_WithNonUtcTimestamp_Throws()
    {
        var local = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => TransactionReview.Create(
            Guid.NewGuid(),
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Approved,
            Guid.NewGuid(),
            local));
    }
}
