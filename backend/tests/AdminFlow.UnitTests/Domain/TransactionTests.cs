using AdminFlow.Domain.Transactions;

namespace AdminFlow.UnitTests.Domain;

public class TransactionTests
{
    private static readonly Guid CreatorId = Guid.NewGuid();

    [Fact]
    public void Create_WithValidData_TrimsFieldsAndStartsAsSubmitted()
    {
        var transaction = Transaction.Create(
            "  Purchase request ", "  Please approve the purchase.  ", CreatorId, null);

        Assert.Equal("Purchase request", transaction.Subject);
        Assert.Equal("Please approve the purchase.", transaction.Body);
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(CreatorId, transaction.CreatedByUserId);
        Assert.Null(transaction.DepartmentId);
        Assert.NotEqual(Guid.Empty, transaction.Id);
        Assert.True(transaction.CreatedAtUtc > DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public void Create_WithDepartment_StoresDepartmentId()
    {
        var departmentId = Guid.NewGuid();

        var transaction = Transaction.Create("Leave request", "Two days.", CreatorId, departmentId);

        Assert.Equal(departmentId, transaction.DepartmentId);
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
    public void Approve_FromSubmitted_SetsStatusAndUpdatedAt()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);

        transaction.Approve();

        Assert.Equal(TransactionStatus.Approved, transaction.Status);
        Assert.NotNull(transaction.UpdatedAtUtc);
    }

    [Fact]
    public void Reject_FromSubmitted_SetsStatusAndUpdatedAt()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);

        transaction.Reject();

        Assert.Equal(TransactionStatus.Rejected, transaction.Status);
        Assert.NotNull(transaction.UpdatedAtUtc);
    }

    [Fact]
    public void Approve_WhenAlreadyApproved_ThrowsAndKeepsStatus()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);
        transaction.Approve();

        Assert.Throws<InvalidOperationException>(transaction.Approve);
        Assert.Equal(TransactionStatus.Approved, transaction.Status);
    }

    [Fact]
    public void Reject_AfterApproval_ThrowsAndKeepsStatus()
    {
        var transaction = Transaction.Create("Purchase request", "Body", CreatorId, null);
        transaction.Approve();

        Assert.Throws<InvalidOperationException>(transaction.Reject);
        Assert.Equal(TransactionStatus.Approved, transaction.Status);
    }
}
