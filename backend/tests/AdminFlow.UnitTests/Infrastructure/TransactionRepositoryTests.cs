using AdminFlow.Application.Transactions;
using AdminFlow.Domain.Common;
using AdminFlow.Domain.Transactions;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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
    public async Task Update_PersistsTheReviewedStatus()
    {
        var transaction = New("Review me", Guid.NewGuid(), null, Moment(1));
        await AddAsync(transaction);

        transaction.Approve();
        _repository.Update(transaction);
        await _repository.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var reloaded = await _repository.FindAsync(transaction.Id);

        Assert.NotNull(reloaded);
        Assert.Equal(TransactionStatus.Approved, reloaded!.Status);
        Assert.NotNull(reloaded.UpdatedAtUtc);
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
    public void Update_MarksOnlyStatusAndUpdatedAtAsModified()
    {
        var transaction = New("Review me", Guid.NewGuid(), null, Moment(1));

        transaction.Approve();
        _repository.Update(transaction);

        var entry = _context.Entry(transaction);
        var modified = entry.Properties
            .Where(property => property.IsModified)
            .Select(property => property.Metadata.Name)
            .OrderBy(name => name)
            .ToArray();

        Assert.Equal(new[] { "Status", "UpdatedAtUtc" }, modified);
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

        stale!.Approve();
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
