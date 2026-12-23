using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Exercises the real <see cref="AuditEntryRepository"/> over a DbContext and checks the
/// EF model that the migration is generated from.
/// </summary>
public sealed class AuditEntryRepositoryTests : IAsyncLifetime
{
    private static readonly Guid ActorId = Guid.NewGuid();
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"audit-{Guid.NewGuid()}")
        .Options;
    private AppDbContext _context = null!;
    private AuditEntryRepository _repository = null!;

    public Task InitializeAsync()
    {
        _context = new AppDbContext(_options);
        _repository = new AuditEntryRepository(_context);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _context.DisposeAsync();

    [Fact]
    public async Task AddAsync_PersistsTheEntry()
    {
        var entityId = Guid.NewGuid();
        var occurredAt = Moment(1);
        var entry = AuditEntry.Create(
            ActorId,
            "admin@example.com",
            AuditActions.UserCreated,
            AuditEntityTypes.User,
            entityId,
            "Created user 'ada@example.com' with role Employee.",
            occurredAt);

        await _repository.AddAsync(entry);
        _context.ChangeTracker.Clear();

        var stored = Assert.Single((await _repository.ListAsync(DefaultQuery())).Items);
        Assert.Equal(entry.Id, stored.Id);
        Assert.Equal(occurredAt, stored.OccurredAtUtc);
        Assert.Equal(ActorId, stored.ActorUserId);
        Assert.Equal("admin@example.com", stored.ActorEmail);
        Assert.Equal(AuditActions.UserCreated, stored.Action);
        Assert.Equal(AuditEntityTypes.User, stored.EntityType);
        Assert.Equal(entityId, stored.EntityId);
        Assert.Equal("Created user 'ada@example.com' with role Employee.", stored.Summary);
    }

    [Fact]
    public async Task ListAsync_ReturnsEntriesNewestFirst()
    {
        await _repository.AddAsync(New("Oldest", Moment(1)));
        await _repository.AddAsync(New("Newest", Moment(3)));
        await _repository.AddAsync(New("Middle", Moment(2)));
        _context.ChangeTracker.Clear();

        var page = await _repository.ListAsync(DefaultQuery());

        Assert.Equal(
            new[] { "Newest", "Middle", "Oldest" },
            page.Items.Select(entry => entry.Summary));
        Assert.Equal(3, page.TotalCount);
    }

    [Fact]
    public async Task ListAsync_WhenEmpty_ReturnsAnEmptyPage()
    {
        var page = await _repository.ListAsync(DefaultQuery());

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
    }

    [Fact]
    public async Task ListAsync_PagesNewestFirstAndCountsAllMatchingRows()
    {
        for (var i = 1; i <= 5; i++)
        {
            await _repository.AddAsync(New($"Entry {i}", Moment(i)));
        }

        _context.ChangeTracker.Clear();

        var first = await _repository.ListAsync(new AuditLogQuery(Page: 1, PageSize: 2));
        var second = await _repository.ListAsync(new AuditLogQuery(Page: 2, PageSize: 2));
        var third = await _repository.ListAsync(new AuditLogQuery(Page: 3, PageSize: 2));
        var beyond = await _repository.ListAsync(new AuditLogQuery(Page: 4, PageSize: 2));
        var huge = await _repository.ListAsync(new AuditLogQuery(Page: int.MaxValue, PageSize: 100));

        Assert.Equal(new[] { "Entry 5", "Entry 4" }, first.Items.Select(entry => entry.Summary));
        Assert.Equal(new[] { "Entry 3", "Entry 2" }, second.Items.Select(entry => entry.Summary));
        Assert.Equal(new[] { "Entry 1" }, third.Items.Select(entry => entry.Summary));
        Assert.Empty(beyond.Items);
        Assert.Empty(huge.Items);
        Assert.Equal(5, first.TotalCount);
        Assert.Equal(5, second.TotalCount);
        Assert.Equal(5, third.TotalCount);
        Assert.Equal(5, beyond.TotalCount);
        Assert.Equal(5, huge.TotalCount);
    }

    [Fact]
    public async Task ListAsync_FiltersByActionAndEntityTypeCaseInsensitivelyBeforePaging()
    {
        await _repository.AddAsync(
            New(AuditActions.UserCreated, AuditEntityTypes.User, "User created 1", Moment(1)));
        await _repository.AddAsync(
            New(AuditActions.UserCreated, AuditEntityTypes.User, "User created 2", Moment(2)));
        await _repository.AddAsync(
            New(AuditActions.UserUpdated, AuditEntityTypes.User, "User updated", Moment(3)));
        await _repository.AddAsync(
            New(AuditActions.DepartmentCreated, AuditEntityTypes.Department, "Department created", Moment(4)));
        await _repository.AddAsync(
            New(AuditActions.TransactionApproved, AuditEntityTypes.Transaction, "Transaction approved", Moment(5)));
        _context.ChangeTracker.Clear();

        var byAction = await _repository.ListAsync(new AuditLogQuery(Action: "USER.CREATED"));
        Assert.Equal(
            new[] { "User created 2", "User created 1" },
            byAction.Items.Select(entry => entry.Summary));
        Assert.Equal(2, byAction.TotalCount);

        var byEntityType = await _repository.ListAsync(new AuditLogQuery(EntityType: "user"));
        Assert.Equal(
            new[] { "User updated", "User created 2", "User created 1" },
            byEntityType.Items.Select(entry => entry.Summary));
        Assert.Equal(3, byEntityType.TotalCount);

        var combined = await _repository.ListAsync(new AuditLogQuery(
            Action: " user.created ", EntityType: " USER "));
        Assert.Equal(
            new[] { "User created 2", "User created 1" },
            combined.Items.Select(entry => entry.Summary));
        Assert.Equal(2, combined.TotalCount);

        var filteredSecondPage = await _repository.ListAsync(
            new AuditLogQuery(Page: 2, PageSize: 1, Action: "user.created"));
        Assert.Equal(new[] { "User created 1" }, filteredSecondPage.Items.Select(entry => entry.Summary));
        Assert.Equal(2, filteredSecondPage.TotalCount);

        var partial = await _repository.ListAsync(new AuditLogQuery(Action: "user"));
        Assert.Empty(partial.Items);
        Assert.Equal(0, partial.TotalCount);

        var blank = await _repository.ListAsync(new AuditLogQuery(
            Page: 2, PageSize: 2, Action: "   ", EntityType: ""));
        Assert.Equal(new[] { "User updated", "User created 2" }, blank.Items.Select(entry => entry.Summary));
        Assert.Equal(5, blank.TotalCount);
    }

    [Fact]
    public async Task ListAsync_WhenTimestampsTie_OrdersByIdDescending()
    {
        var lowerId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var higherId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var lower = New("Lower id", Moment(1));
        var higher = New("Higher id", Moment(1));
        SetId(lower, lowerId);
        SetId(higher, higherId);
        await _repository.AddAsync(lower);
        await _repository.AddAsync(higher);
        _context.ChangeTracker.Clear();

        var page = await _repository.ListAsync(DefaultQuery());

        Assert.Equal(new[] { "Higher id", "Lower id" }, page.Items.Select(entry => entry.Summary));
        Assert.Equal(2, page.TotalCount);
    }

    [Fact]
    public async Task ListAsync_ComparesStoredActionAndEntityTypeCaseInsensitively()
    {
        await _repository.AddAsync(New("User.Created", "User", "Mixed casing", Moment(1)));
        _context.ChangeTracker.Clear();

        var byAction = await _repository.ListAsync(new AuditLogQuery(Action: "user.created"));
        Assert.Equal(new[] { "Mixed casing" }, byAction.Items.Select(entry => entry.Summary));
        Assert.Equal(1, byAction.TotalCount);

        var byEntityType = await _repository.ListAsync(new AuditLogQuery(EntityType: "USER"));
        Assert.Equal(new[] { "Mixed casing" }, byEntityType.Items.Select(entry => entry.Summary));
        Assert.Equal(1, byEntityType.TotalCount);

        var combined = await _repository.ListAsync(new AuditLogQuery(
            Action: " user.created ", EntityType: " user "));
        Assert.Equal(new[] { "Mixed casing" }, combined.Items.Select(entry => entry.Summary));
        Assert.Equal(1, combined.TotalCount);

        var mismatchedCombination = await _repository.ListAsync(new AuditLogQuery(
            Action: " user.created ", EntityType: " department "));
        Assert.Empty(mismatchedCombination.Items);
        Assert.Equal(0, mismatchedCombination.TotalCount);
    }

    [Fact]
    public async Task ListAsync_DoesNotTrackReturnedEntries()
    {
        await _repository.AddAsync(New("Tracked?", Moment(1)));
        _context.ChangeTracker.Clear();

        var page = await _repository.ListAsync(DefaultQuery());

        Assert.Single(page.Items);
        Assert.Empty(_context.ChangeTracker.Entries<AuditEntry>());
    }

    [Fact]
    public void Model_ConfiguresAuditQueryIndexesAndNoForeignKeys()
    {
        // Column types and indexes are relational metadata, so inspect the SQL Server model.
        var sqlOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=.;Database=AdminFlowModelOnly;Trusted_Connection=True;")
            .Options;
        using var context = new AppDbContext(sqlOptions);
        var model = context.GetService<
            Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
        var entity = model.FindEntityType(typeof(AuditEntry));

        Assert.NotNull(entity);
        Assert.Equal("AuditEntries", entity!.GetTableName());

        var occurredAt = entity.FindProperty(nameof(AuditEntry.OccurredAtUtc));
        Assert.NotNull(occurredAt);
        Assert.Equal("datetime2", occurredAt!.GetColumnType());
        Assert.False(occurredAt!.IsNullable);

        var actionNormalized = entity.FindProperty(nameof(AuditEntry.ActionNormalized));
        Assert.NotNull(actionNormalized);
        Assert.Equal("nvarchar(100)", actionNormalized!.GetColumnType());
        Assert.Equal(AuditEntry.ActionMaxLength, actionNormalized.GetMaxLength());
        Assert.False(actionNormalized.IsNullable);

        var entityTypeNormalized = entity.FindProperty(nameof(AuditEntry.EntityTypeNormalized));
        Assert.NotNull(entityTypeNormalized);
        Assert.Equal("nvarchar(100)", entityTypeNormalized!.GetColumnType());
        Assert.Equal(AuditEntry.EntityTypeMaxLength, entityTypeNormalized.GetMaxLength());
        Assert.False(entityTypeNormalized.IsNullable);

        var indexes = entity.GetIndexes()
            .ToDictionary(
                index => index.GetDatabaseName() ?? index.GetDefaultDatabaseName() ?? string.Empty);
        Assert.Equal(
            new[]
            {
                "IX_AuditEntries_ActionNormalized_OccurredAtUtc_Id",
                "IX_AuditEntries_ActorUserId",
                "IX_AuditEntries_EntityTypeNormalized_OccurredAtUtc_Id",
                "IX_AuditEntries_OccurredAtUtc_Id"
            },
            indexes.Keys.OrderBy(name => name, StringComparer.Ordinal));

        AssertIndex(
            indexes["IX_AuditEntries_OccurredAtUtc_Id"],
            [nameof(AuditEntry.OccurredAtUtc), nameof(AuditEntry.Id)],
            [true, true]);
        AssertIndex(
            indexes["IX_AuditEntries_ActionNormalized_OccurredAtUtc_Id"],
            [
                nameof(AuditEntry.ActionNormalized),
                nameof(AuditEntry.OccurredAtUtc),
                nameof(AuditEntry.Id)
            ],
            [false, true, true],
            [nameof(AuditEntry.EntityTypeNormalized)]);
        AssertIndex(
            indexes["IX_AuditEntries_EntityTypeNormalized_OccurredAtUtc_Id"],
            [
                nameof(AuditEntry.EntityTypeNormalized),
                nameof(AuditEntry.OccurredAtUtc),
                nameof(AuditEntry.Id)
            ],
            [false, true, true],
            [nameof(AuditEntry.ActionNormalized)]);

        Assert.Equal(AuditEntry.ActorEmailMaxLength,
            entity.FindProperty(nameof(AuditEntry.ActorEmail))!.GetMaxLength());
        Assert.Equal(AuditEntry.ActionMaxLength,
            entity.FindProperty(nameof(AuditEntry.Action))!.GetMaxLength());
        Assert.Equal(AuditEntry.EntityTypeMaxLength,
            entity.FindProperty(nameof(AuditEntry.EntityType))!.GetMaxLength());
        Assert.Equal(AuditEntry.SummaryMaxLength,
            entity.FindProperty(nameof(AuditEntry.Summary))!.GetMaxLength());

        // No FK to users or target entities, so deleting them never cascades audit rows.
        Assert.Empty(entity.GetForeignKeys());
    }

    private static AuditLogQuery DefaultQuery() => new();

    private static void AssertIndex(
        Microsoft.EntityFrameworkCore.Metadata.IIndex index,
        string[] properties,
        bool[] descending,
        string[]? includeProperties = null)
    {
        Assert.Equal(properties, index.Properties.Select(property => property.Name));
        // EF 10 stores an empty IsDescending list as "every column descending".
        var actual = index.IsDescending switch
        {
            null => Enumerable.Repeat(false, properties.Length).ToArray(),
            { Count: 0 } => Enumerable.Repeat(true, properties.Length).ToArray(),
            var values => values.ToArray()
        };
        Assert.Equal(descending, actual);
        Assert.Equal(
            includeProperties ?? [],
            index.GetIncludeProperties() ?? []);
    }

    private static void SetId(AuditEntry entry, Guid id) =>
        typeof(AuditEntry)
            .GetProperty(nameof(AuditEntry.Id))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(entry, [id]);

    private static AuditEntry New(string summary, DateTime occurredAtUtc) =>
        New(AuditActions.DepartmentUpdated, AuditEntityTypes.Department, summary, occurredAtUtc);

    private static AuditEntry New(
        string action, string entityType, string summary, DateTime occurredAtUtc) =>
        AuditEntry.Create(
            ActorId,
            "admin@example.com",
            action,
            entityType,
            Guid.NewGuid(),
            summary,
            occurredAtUtc);

    private static DateTime Moment(int minuteOffset) =>
        new DateTime(2026, 4, 1, 10, 0, 0, DateTimeKind.Utc).AddMinutes(minuteOffset);
}
