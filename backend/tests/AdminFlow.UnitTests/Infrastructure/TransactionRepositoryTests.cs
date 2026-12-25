using System.Text.RegularExpressions;
using AdminFlow.Application.Transactions;
using AdminFlow.Domain.Common;
using AdminFlow.Domain.Transactions;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Exercises the real <see cref="TransactionRepository"/> query over a DbContext so that
/// predicate, ordering, or limit regressions cannot hide behind the unit-test fake.
/// </summary>
public sealed class TransactionRepositoryTests : IAsyncLifetime
{
    private readonly Guid _departmentId = Guid.NewGuid();
    private readonly Guid _otherDepartmentId = Guid.NewGuid();
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"transactions-{Guid.NewGuid()}")
        .Options;
    private AppDbContext _context = null!;
    private TransactionRepository _repository = null!;

    private DbContextOptions<AppDbContext> Options => _options;

    public Task InitializeAsync()
    {
        _context = new AppDbContext(_options);
        _repository = new TransactionRepository(_context);

        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _context.DisposeAsync();

    [Fact]
    public async Task GetAsync_WithOwnFilter_ReturnsOnlyTheCallersTransactions()
    {
        var callerId = Guid.NewGuid();
        await AddAsync(
            New("Mine", callerId, _departmentId, Moment(1)),
            New("Same department, other user", Guid.NewGuid(), _departmentId, Moment(2)),
            New("Other department, other user", Guid.NewGuid(), _otherDepartmentId, Moment(3)));

        var rows = await _repository.GetAsync(new TransactionFilter(callerId, null));

        Assert.Equal(new[] { "Mine" }, rows.Select(row => row.Subject));
    }

    [Fact]
    public async Task GetAsync_WithDepartmentFilter_ReturnsDepartmentAndOwnRows()
    {
        var callerId = Guid.NewGuid();
        await AddAsync(
            New("Other department", Guid.NewGuid(), _otherDepartmentId, Moment(1)),
            New("No department", Guid.NewGuid(), null, Moment(2)),
            New("In department", Guid.NewGuid(), _departmentId, Moment(3)),
            New("Own from old department", callerId, _otherDepartmentId, Moment(4)));

        var rows = await _repository.GetAsync(new TransactionFilter(callerId, _departmentId));

        Assert.Equal(
            new[] { "Own from old department", "In department" },
            rows.Select(row => row.Subject));
    }

    [Fact]
    public async Task GetAsync_WithoutFilter_ReturnsEverythingNewestFirst()
    {
        await AddAsync(
            New("Oldest", Guid.NewGuid(), _departmentId, Moment(1)),
            New("Newest", Guid.NewGuid(), null, Moment(3)),
            New("Middle", Guid.NewGuid(), _otherDepartmentId, Moment(2)));

        var rows = await _repository.GetAsync(new TransactionFilter(null, null));

        Assert.Equal(new[] { "Newest", "Middle", "Oldest" }, rows.Select(row => row.Subject));
    }

    [Fact]
    public async Task GetAsync_CapsTheListAtFifty()
    {
        var transactions = Enumerable.Range(0, 55)
            .Select(index => New($"Row {index:00}", Guid.NewGuid(), _departmentId, Moment(index)))
            .ToArray();
        await AddAsync(transactions);

        var rows = await _repository.GetAsync(new TransactionFilter(null, null));

        Assert.Equal(50, rows.Count);
        Assert.Equal("Row 54", rows[0].Subject);
        Assert.DoesNotContain(
            rows,
            row => row.Subject is "Row 00" or "Row 01" or "Row 02" or "Row 03" or "Row 04");
    }

    [Fact]
    public async Task FindAsync_ReturnsTheTransactionOrNull()
    {
        var transaction = New("Find me", Guid.NewGuid(), null, Moment(1));
        await AddAsync(transaction);

        Assert.NotNull(await _repository.FindAsync(transaction.Id));
        Assert.Null(await _repository.FindAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Update_PersistsTheCompletedStatusAndClearsTheStep()
    {
        var transaction = New("Review me", Guid.NewGuid(), null, Moment(1));
        await AddAsync(transaction);

        transaction.Approve(Guid.NewGuid());
        _repository.Update(transaction);
        await _repository.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var reloaded = await _repository.FindAsync(transaction.Id);

        Assert.NotNull(reloaded);
        Assert.Equal(TransactionStatus.Approved, reloaded!.Status);
        Assert.Null(reloaded.CurrentStep);
        Assert.NotNull(reloaded.UpdatedAtUtc);
    }

    [Fact]
    public async Task Update_PersistsTheIntermediateStepAndReviewTogether()
    {
        var managerId = Guid.NewGuid();
        var transaction = New("Team request", Guid.NewGuid(), _departmentId, Moment(1));
        await AddAsync(transaction);

        var review = transaction.Approve(managerId);
        _repository.Update(transaction);
        _repository.AddReview(review);
        await _repository.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var reloaded = await _repository.FindAsync(transaction.Id);
        var history = await _repository.GetReviewsAsync(transaction.Id);

        Assert.NotNull(reloaded);
        Assert.Equal(TransactionStatus.Submitted, reloaded!.Status);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, reloaded.CurrentStep);
        var saved = Assert.Single(history);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, saved.Step);
        Assert.Equal(TransactionReviewDecision.Approved, saved.Decision);
        Assert.Equal(managerId, saved.ReviewerUserId);
        Assert.Equal(transaction.Id, saved.TransactionId);
    }

    [Fact]
    public async Task AddReview_PersistsHistoryOrderedByReviewedAtUtc()
    {
        var transaction = New("History order", Guid.NewGuid(), _departmentId, Moment(1));
        await AddAsync(transaction);
        var managerReview = TransactionReview.Create(
            transaction.Id,
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Approved,
            Guid.NewGuid(),
            Moment(2));
        var adminReview = TransactionReview.Create(
            transaction.Id,
            TransactionWorkflowStep.SystemAdminApproval,
            TransactionReviewDecision.Approved,
            Guid.NewGuid(),
            Moment(3));

        // Insertion order must not decide display order.
        _repository.AddReview(adminReview);
        _repository.AddReview(managerReview);
        await _repository.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var history = await _repository.GetReviewsAsync(transaction.Id);

        Assert.Equal(2, history.Count);
        Assert.Equal(managerReview.Id, history[0].Id);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, history[0].Step);
        Assert.Equal(adminReview.Id, history[1].Id);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, history[1].Step);
        Assert.Equal(TransactionReviewDecision.Approved, history[1].Decision);
    }

    [Fact]
    public async Task AddReview_PersistsCommentAndNullForCommentlessReview()
    {
        var transaction = New("Comment history", Guid.NewGuid(), _departmentId, Moment(1));
        await AddAsync(transaction);
        var withComment = TransactionReview.Create(
            transaction.Id,
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Approved,
            Guid.NewGuid(),
            Moment(2),
            "  Looks good.\nProceed to admin.  ");
        var withoutComment = TransactionReview.Create(
            transaction.Id,
            TransactionWorkflowStep.SystemAdminApproval,
            TransactionReviewDecision.Approved,
            Guid.NewGuid(),
            Moment(3));

        _repository.AddReview(withComment);
        _repository.AddReview(withoutComment);
        await _repository.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var history = await _repository.GetReviewsAsync(transaction.Id);

        Assert.Equal(2, history.Count);
        Assert.Equal("Looks good.\nProceed to admin.", history[0].Comment);
        Assert.Null(history[1].Comment);
    }

    [Fact]
    public async Task GetReviewsAsync_ReturnsOnlyTheRequestedTransactionsHistory()
    {
        var first = New("First", Guid.NewGuid(), _departmentId, Moment(1));
        var second = New("Second", Guid.NewGuid(), _departmentId, Moment(2));
        await AddAsync(first, second);
        _repository.AddReview(TransactionReview.Create(
            first.Id,
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Approved,
            Guid.NewGuid(),
            Moment(2)));
        _repository.AddReview(TransactionReview.Create(
            second.Id,
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Rejected,
            Guid.NewGuid(),
            Moment(3)));
        await _repository.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var history = await _repository.GetReviewsAsync(first.Id);

        Assert.Equal(TransactionReviewDecision.Approved, Assert.Single(history).Decision);
    }

    [Fact]
    public async Task GetInboxAsync_ForManager_ReturnsOnlyDepartmentManagerStepInThatDepartment()
    {
        var pendingOlder = New("Pending older", Guid.NewGuid(), _departmentId, Moment(1));
        var pendingNewer = New("Pending newer", Guid.NewGuid(), _departmentId, Moment(2));
        var otherDepartment = New("Other department", Guid.NewGuid(), _otherDepartmentId, Moment(3));
        var waitingAdmin = New("Waiting admin", Guid.NewGuid(), _departmentId, Moment(4));
        waitingAdmin.Approve(Guid.NewGuid());
        var completed = New("Completed", Guid.NewGuid(), _departmentId, Moment(5));
        completed.Reject(Guid.NewGuid());
        await AddAsync(pendingOlder, pendingNewer, otherDepartment, waitingAdmin, completed);
        // Approvals mutate the tracked instances after AddAsync; persist those states.
        _context.Transactions.Update(waitingAdmin);
        _context.Transactions.Update(completed);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var rows = await _repository.GetInboxAsync(new TransactionInboxFilter(
            TransactionWorkflowStep.DepartmentManagerReview, _departmentId));

        Assert.Equal(
            new[] { "Pending newer", "Pending older" },
            rows.Select(row => row.Subject));
    }

    [Fact]
    public async Task GetInboxAsync_ForSystemAdmin_ReturnsAdminStepForAnyDepartment()
    {
        var olderNoDepartment = New("Older no department", Guid.NewGuid(), null, Moment(1));
        var stillWithManager = New("Still with manager", Guid.NewGuid(), _departmentId, Moment(2));
        var newerAfterManager = New("Newer after manager", Guid.NewGuid(), _otherDepartmentId, Moment(3));
        newerAfterManager.Approve(Guid.NewGuid());
        var completed = New("Completed", Guid.NewGuid(), null, Moment(4));
        completed.Approve(Guid.NewGuid());
        await AddAsync(olderNoDepartment, stillWithManager, newerAfterManager, completed);
        _context.Transactions.Update(newerAfterManager);
        _context.Transactions.Update(completed);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var rows = await _repository.GetInboxAsync(new TransactionInboxFilter(
            TransactionWorkflowStep.SystemAdminApproval, null));

        Assert.Equal(
            new[] { "Newer after manager", "Older no department" },
            rows.Select(row => row.Subject));
    }

    [Fact]
    public void InboxQuery_OnSqlServer_TranslatesStepAndStatusToStringPredicatesWithLimit()
    {
        var sqlOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=.;Database=AdminFlowModelOnly;Trusted_Connection=True;")
            .Options;
        using var context = new AppDbContext(sqlOptions);
        var repository = new TransactionRepository(context);
        var departmentId = Guid.NewGuid();

        var managerSql = NormalizeSql(repository.BuildInboxQuery(new TransactionInboxFilter(
            TransactionWorkflowStep.DepartmentManagerReview, departmentId)).ToQueryString());
        Assert.Matches(@"\[Status\] = (N'Submitted'|@\w+)", managerSql);
        Assert.Matches(@"\[CurrentStep\] = (N'DepartmentManagerReview'|@\w+)", managerSql);
        Assert.Matches(@"\[DepartmentId\] = @\w+", managerSql);
        Assert.Matches(@"ORDER BY \[CreatedAtUtc\] DESC, \[Id\]( ASC)?", managerSql);
        Assert.DoesNotContain("[Id] DESC", managerSql);
        AssertLimitedToFifty(managerSql);

        var adminSql = NormalizeSql(repository.BuildInboxQuery(new TransactionInboxFilter(
            TransactionWorkflowStep.SystemAdminApproval, null)).ToQueryString());
        Assert.Matches(@"\[Status\] = (N'Submitted'|@\w+)", adminSql);
        Assert.Matches(@"\[CurrentStep\] = (N'SystemAdminApproval'|@\w+)", adminSql);
        Assert.DoesNotContain("[DepartmentId] =", adminSql);
        Assert.Matches(@"ORDER BY \[CreatedAtUtc\] DESC, \[Id\]( ASC)?", adminSql);
        Assert.DoesNotContain("[Id] DESC", adminSql);
        AssertLimitedToFifty(adminSql);
    }

    private static void AssertLimitedToFifty(string sql)
    {
        // Take(50) without Skip translates to SQL Server TOP(@p) with @p declared as 50.
        Assert.Matches(@"DECLARE @\w+ int = 50", sql);
        Assert.Matches(@"SELECT TOP\(@\w+\)", sql);
    }

    private static string NormalizeSql(string sql)
    {
        var collapsed = Regex.Replace(sql, @"\s+", " ").Trim();
        // Alias qualifiers are an EF formatting detail; assert the semantic query shape instead.
        return Regex.Replace(collapsed, @"(""[^""]+""|\[[^\]]+\])\.", "");
    }

    [Fact]
    public async Task GetInboxAsync_CapsTheListAtFifty()
    {
        var transactions = Enumerable.Range(0, 55)
            .Select(index => New($"Row {index:00}", Guid.NewGuid(), null, Moment(index)))
            .ToArray();
        await AddAsync(transactions);

        var rows = await _repository.GetInboxAsync(new TransactionInboxFilter(
            TransactionWorkflowStep.SystemAdminApproval, null));

        Assert.Equal(50, rows.Count);
        Assert.Equal("Row 54", rows[0].Subject);
        Assert.Equal("Row 05", rows[^1].Subject);
    }

    [Fact]
    public void Model_ConfiguresWorkflowStepColumnAndReviewHistoryTable()
    {
        // Column types and indexes are relational metadata, so inspect the SQL Server model.
        var sqlOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=.;Database=AdminFlowModelOnly;Trusted_Connection=True;")
            .Options;
        using var context = new AppDbContext(sqlOptions);
        var model = context.GetService<IDesignTimeModel>().Model;

        var transaction = model.FindEntityType(typeof(Transaction));
        Assert.NotNull(transaction);
        var currentStep = transaction!.FindProperty(nameof(Transaction.CurrentStep));
        Assert.NotNull(currentStep);
        Assert.True(currentStep!.IsNullable);
        Assert.Equal("nvarchar(40)", currentStep.GetColumnType());
        Assert.Equal(TransactionReview.StepMaxLength, currentStep.GetMaxLength());

        var review = model.FindEntityType(typeof(TransactionReview));
        Assert.NotNull(review);
        Assert.Equal("TransactionReviews", review!.GetTableName());

        var step = review.FindProperty(nameof(TransactionReview.Step));
        Assert.NotNull(step);
        Assert.False(step!.IsNullable);
        Assert.Equal("nvarchar(40)", step.GetColumnType());
        Assert.Equal(TransactionReview.StepMaxLength, step.GetMaxLength());

        var decision = review.FindProperty(nameof(TransactionReview.Decision));
        Assert.NotNull(decision);
        Assert.False(decision!.IsNullable);
        Assert.Equal("nvarchar(20)", decision.GetColumnType());
        Assert.Equal(TransactionReview.DecisionMaxLength, decision.GetMaxLength());

        var reviewedAt = review.FindProperty(nameof(TransactionReview.ReviewedAtUtc));
        Assert.NotNull(reviewedAt);
        Assert.False(reviewedAt!.IsNullable);
        Assert.Equal("datetime2", reviewedAt.GetColumnType());
        Assert.False(review.FindProperty(nameof(TransactionReview.ReviewerUserId))!.IsNullable);

        var foreignKey = Assert.Single(review.GetForeignKeys());
        Assert.Equal(
            nameof(TransactionReview.TransactionId),
            Assert.Single(foreignKey.Properties).Name);
        Assert.Equal("Transactions", foreignKey.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);

        var index = Assert.Single(review.GetIndexes());
        Assert.Equal(
            new[]
            {
                nameof(TransactionReview.TransactionId),
                nameof(TransactionReview.ReviewedAtUtc)
            },
            index.Properties.Select(property => property.Name));
        Assert.False(index.IsUnique);
    }

    [Fact]
    public void Model_ConfiguresReviewCommentAsOptionalNvarchar1000()
    {
        var sqlOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=.;Database=AdminFlowModelOnly;Trusted_Connection=True;")
            .Options;
        using var context = new AppDbContext(sqlOptions);
        var model = context.GetService<IDesignTimeModel>().Model;

        var review = model.FindEntityType(typeof(TransactionReview));
        Assert.NotNull(review);
        var comment = review!.FindProperty(nameof(TransactionReview.Comment));
        Assert.NotNull(comment);
        Assert.True(comment!.IsNullable);
        Assert.Equal("nvarchar(1000)", comment.GetColumnType());
        Assert.Equal(TransactionReview.CommentMaxLength, comment.GetMaxLength());
        Assert.Equal(typeof(string), comment.ClrType);
    }

    [Fact]
    public void Model_ConfiguresRowVersionAsAConcurrencyToken()
    {
        var property = _context.Model
            .FindEntityType(typeof(Transaction))!
            .FindProperty(nameof(Transaction.RowVersion))!;

        Assert.True(property.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, property.ValueGenerated);
    }

    [Fact]
    public void Update_MarksOnlyWorkflowColumnsAndUpdatedAtAsModified()
    {
        var transaction = New("Review me", Guid.NewGuid(), null, Moment(1));

        transaction.Approve(Guid.NewGuid());
        _repository.Update(transaction);

        var entry = _context.Entry(transaction);
        var modified = entry.Properties
            .Where(property => property.IsModified)
            .Select(property => property.Metadata.Name)
            .OrderBy(name => name)
            .ToArray();

        Assert.Equal(
            new[] { "CurrentStep", "Status", "UpdatedAtUtc" },
            modified);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenRowVersionMovedOn_ThrowsConcurrencyConflict()
    {
        var transaction = New("Race me", Guid.NewGuid(), null, Moment(1));
        _context.Transactions.Add(transaction);
        _context.Entry(transaction).Property(t => t.RowVersion).CurrentValue = [1];
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var stale = await _repository.FindAsync(transaction.Id);
        Assert.NotNull(stale);

        using var competingContext = new AppDbContext(Options);
        var competing = await competingContext.Transactions.SingleAsync(t => t.Id == transaction.Id);
        var competingEntry = competingContext.Entry(competing);
        competingEntry.Property(t => t.RowVersion).OriginalValue = [1];
        competingEntry.Property(t => t.RowVersion).CurrentValue = [2];
        competingEntry.Property(t => t.RowVersion).IsModified = true;
        await competingContext.SaveChangesAsync();

        stale!.Approve(Guid.NewGuid());
        _repository.Update(stale);

        await Assert.ThrowsAsync<ConcurrencyConflictException>(
            () => _repository.SaveChangesAsync());
    }

    private async Task AddAsync(params Transaction[] transactions)
    {
        _context.Transactions.AddRange(transactions);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private static Transaction New(
        string subject, Guid createdByUserId, Guid? departmentId, DateTime createdAtUtc)
    {
        var transaction =
            Transaction.Create(subject, "Body", createdByUserId, departmentId);

        // Timestamps are generated at creation; pin them so ordering is deterministic.
        typeof(Entity)
            .GetProperty(nameof(Entity.CreatedAtUtc))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(transaction, [createdAtUtc]);

        return transaction;
    }

    private static DateTime Moment(int minuteOffset) =>
        new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(minuteOffset);
}
