using AdminFlow.Domain.Transactions;

namespace AdminFlow.UnitTests.Domain;

public class TransactionTests
{
    private static readonly Guid CreatorId = Guid.NewGuid();
    private static readonly Guid ReviewerId = Guid.NewGuid();

    [Fact]
    public void Create_WithValidData_TrimsFieldsAndStartsAsSubmitted()
    {
        var transaction = Transaction.Create(
            "  Purchase request ", "  Please approve the purchase.  ", CreatorId, null);

        Assert.Equal("Purchase request", transaction.Subject);
        Assert.Equal("Please approve the purchase.", transaction.Body);
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, transaction.CurrentStep);
        Assert.Equal(CreatorId, transaction.CreatedByUserId);
        Assert.Null(transaction.DepartmentId);
        Assert.NotEqual(Guid.Empty, transaction.Id);
        Assert.True(transaction.CreatedAtUtc > DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public void Create_WithDepartment_StoresDepartmentIdAndStartsAtManagerReview()
    {
        var departmentId = Guid.NewGuid();

        var transaction = Transaction.Create("Leave request", "Two days.", CreatorId, departmentId);

        Assert.Equal(departmentId, transaction.DepartmentId);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
    }

    [Theory]
    [InlineData("", "Body")]
    [InlineData("   ", "Body")]
    [InlineData("Subject", "")]
    [InlineData("Subject", "   ")]
    public void Create_WithMissingSubjectOrBody_Throws(string subject, string body)
    {
        Assert.Throws<ArgumentException>(() => Transaction.Create(subject, body, CreatorId, null));
    }

    [Fact]
    public void Create_WithOverlongSubject_Throws()
    {
        var subject = new string('a', 201);

        Assert.Throws<ArgumentException>(() => Transaction.Create(subject, "Body", CreatorId, null));
    }

    [Fact]
    public void Create_WithOverlongBody_Throws()
    {
        var body = new string('a', 4001);

        Assert.Throws<ArgumentException>(() => Transaction.Create("Subject", body, CreatorId, null));
    }

    [Fact]
    public void Create_WithoutCreator_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => Transaction.Create("Subject", "Body", Guid.Empty, null));
    }

    [Fact]
    public void Approve_WithoutDepartment_CompletesInSingleAdminStep()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);

        var review = transaction.Approve(ReviewerId);

        Assert.Equal(TransactionStatus.Approved, transaction.Status);
        Assert.Null(transaction.CurrentStep);
        Assert.NotNull(transaction.UpdatedAtUtc);
        Assert.NotEqual(Guid.Empty, review.Id);
        Assert.Equal(transaction.Id, review.TransactionId);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, review.Step);
        Assert.Equal(TransactionReviewDecision.Approved, review.Decision);
        Assert.Equal(ReviewerId, review.ReviewerUserId);
        Assert.True(review.ReviewedAtUtc > DateTime.UtcNow.AddMinutes(-1));
        Assert.Equal(DateTimeKind.Utc, review.ReviewedAtUtc.Kind);
    }

    [Fact]
    public void Approve_WithDepartment_MovesToSystemAdminApprovalBeforeCompleting()
    {
        var departmentId = Guid.NewGuid();
        var transaction = Transaction.Create("Leave request", "Body", CreatorId, departmentId);

        var managerReview = transaction.Approve(ReviewerId);

        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, transaction.CurrentStep);
        Assert.NotNull(transaction.UpdatedAtUtc);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, managerReview.Step);
        Assert.Equal(TransactionReviewDecision.Approved, managerReview.Decision);
        Assert.Equal(ReviewerId, managerReview.ReviewerUserId);

        var adminReviewerId = Guid.NewGuid();
        var adminReview = transaction.Approve(adminReviewerId);

        Assert.Equal(TransactionStatus.Approved, transaction.Status);
        Assert.Null(transaction.CurrentStep);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, adminReview.Step);
        Assert.Equal(TransactionReviewDecision.Approved, adminReview.Decision);
        Assert.Equal(adminReviewerId, adminReview.ReviewerUserId);
    }

    [Fact]
    public void Reject_AtDepartmentManagerReview_SetsRejectedAndRecordsStep()
    {
        var transaction = Transaction.Create(
            "Leave request", "Body", CreatorId, Guid.NewGuid());

        var review = transaction.Reject(ReviewerId);

        Assert.Equal(TransactionStatus.Rejected, transaction.Status);
        Assert.Null(transaction.CurrentStep);
        Assert.NotNull(transaction.UpdatedAtUtc);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, review.Step);
        Assert.Equal(TransactionReviewDecision.Rejected, review.Decision);
        Assert.Equal(ReviewerId, review.ReviewerUserId);
    }

    [Fact]
    public void Reject_AtSystemAdminApproval_SetsRejectedAndRecordsStep()
    {
        var transaction = Transaction.Create(
            "Leave request", "Body", CreatorId, Guid.NewGuid());
        transaction.Approve(ReviewerId);

        var adminReviewerId = Guid.NewGuid();
        var review = transaction.Reject(adminReviewerId);

        Assert.Equal(TransactionStatus.Rejected, transaction.Status);
        Assert.Null(transaction.CurrentStep);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, review.Step);
        Assert.Equal(TransactionReviewDecision.Rejected, review.Decision);
        Assert.Equal(adminReviewerId, review.ReviewerUserId);
    }

    [Fact]
    public void Reject_WithoutDepartment_RecordsSystemAdminStep()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);

        var review = transaction.Reject(ReviewerId);

        Assert.Equal(TransactionStatus.Rejected, transaction.Status);
        Assert.Null(transaction.CurrentStep);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, review.Step);
        Assert.Equal(TransactionReviewDecision.Rejected, review.Decision);
    }

    [Fact]
    public void Approve_WhenAlreadyApproved_ThrowsAndKeepsStatus()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);
        transaction.Approve(ReviewerId);

        Assert.Throws<InvalidOperationException>(() => transaction.Approve(Guid.NewGuid()));
        Assert.Equal(TransactionStatus.Approved, transaction.Status);
        Assert.Null(transaction.CurrentStep);
    }

    [Fact]
    public void Reject_AfterApproval_ThrowsAndKeepsStatus()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);
        transaction.Approve(ReviewerId);

        Assert.Throws<InvalidOperationException>(() => transaction.Reject(Guid.NewGuid()));
        Assert.Equal(TransactionStatus.Approved, transaction.Status);
    }

    [Fact]
    public void Reject_AfterRejection_ThrowsAndKeepsStatus()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);
        transaction.Reject(ReviewerId);

        Assert.Throws<InvalidOperationException>(() => transaction.Reject(Guid.NewGuid()));
        Assert.Equal(TransactionStatus.Rejected, transaction.Status);
    }

    [Fact]
    public void Approve_WithEmptyReviewer_ThrowsAndKeepsWorkflowState()
    {
        var transaction = Transaction.Create(
            "Leave request", "Body", CreatorId, Guid.NewGuid());

        Assert.Throws<ArgumentException>(() => transaction.Approve(Guid.Empty));
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
    }

    [Fact]
    public void Reject_WithEmptyReviewer_ThrowsAndKeepsWorkflowState()
    {
        var transaction = Transaction.Create(
            "Leave request", "Body", CreatorId, Guid.NewGuid());

        Assert.Throws<ArgumentException>(() => transaction.Reject(Guid.Empty));
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
    }

    [Fact]
    public void Approve_WithComment_RecordsTrimmedComment()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);

        var review = transaction.Approve(ReviewerId, "  Looks good.\nProceed.  ");

        Assert.Equal("Looks good.\nProceed.", review.Comment);
        Assert.Equal(TransactionStatus.Approved, transaction.Status);
    }

    [Fact]
    public void Approve_WithoutComment_RecordsNullComment()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);

        var review = transaction.Approve(ReviewerId);

        Assert.Null(review.Comment);
    }

    [Fact]
    public void Reject_WithComment_RecordsTrimmedComment()
    {
        var transaction = Transaction.Create(
            "Leave request", "Body", CreatorId, Guid.NewGuid());

        var review = transaction.Reject(ReviewerId, "  Missing receipt.  ");

        Assert.Equal("Missing receipt.", review.Comment);
        Assert.Equal(TransactionStatus.Rejected, transaction.Status);
    }

    [Fact]
    public void Reject_WithBlankComment_RecordsNullComment()
    {
        var transaction = Transaction.Create(
            "Leave request", "Body", CreatorId, Guid.NewGuid());

        var review = transaction.Reject(ReviewerId, "   ");

        Assert.Null(review.Comment);
    }

    [Fact]
    public void Approve_WithOverlongComment_ThrowsAndKeepsWorkflowState()
    {
        var transaction = Transaction.Create(
            "Leave request", "Body", CreatorId, Guid.NewGuid());
        var comment = new string('a', TransactionReview.CommentMaxLength + 1);

        Assert.Throws<ArgumentException>(() => transaction.Approve(ReviewerId, comment));
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
        Assert.Null(transaction.UpdatedAtUtc);
    }

    [Fact]
    public void Reject_WithOverlongComment_ThrowsAndKeepsWorkflowState()
    {
        var transaction = Transaction.Create(
            "Leave request", "Body", CreatorId, Guid.NewGuid());
        var comment = new string('a', TransactionReview.CommentMaxLength + 1);

        Assert.Throws<ArgumentException>(() => transaction.Reject(ReviewerId, comment));
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
        Assert.Null(transaction.UpdatedAtUtc);
    }
}
