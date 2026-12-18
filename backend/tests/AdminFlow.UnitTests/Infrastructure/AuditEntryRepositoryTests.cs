using AdminFlow.Domain.Auditing;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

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

        var stored = Assert.Single(await _repository.ListAsync());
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

        var entries = await _repository.ListAsync();

        Assert.Equal(
            new[] { "Newest", "Middle", "Oldest" },
            entries.Select(entry => entry.Summary));
    }

    [Fact]
    public async Task ListAsync_WhenEmpty_ReturnsAnEmptyList()
    {
        Assert.Empty(await _repository.ListAsync());
    }

    [Fact]
    public void Model_ConfiguresUtcTimestampIndexesAndNoForeignKeys()
    {
        // Column types and indexes are relational metadata, so inspect the SQL Server model.
        var sqlOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=.;Database=AdminFlowModelOnly;Trusted_Connection=True;")
            .Options;
        using var context = new AppDbContext(sqlOptions);
        var entity = context.Model.FindEntityType(typeof(AuditEntry));

        Assert.NotNull(entity);
        Assert.Equal("AuditEntries", entity!.GetTableName());

        var occurredAt = entity.FindProperty(nameof(AuditEntry.OccurredAtUtc));
        Assert.NotNull(occurredAt);
        Assert.Equal("datetime2", occurredAt!.GetColumnType());
        Assert.False(occurredAt!.IsNullable);

        var indexes = entity.GetIndexes()
            .Select(index => string.Join(",", index.Properties.Select(property => property.Name)))
            .ToList();
        Assert.Contains(nameof(AuditEntry.OccurredAtUtc), indexes);
        Assert.Contains(nameof(AuditEntry.ActorUserId), indexes);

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

    private static AuditEntry New(string summary, DateTime occurredAtUtc) =>
        AuditEntry.Create(
            ActorId,
            "admin@example.com",
            AuditActions.DepartmentUpdated,
            AuditEntityTypes.Department,
            Guid.NewGuid(),
            summary,
            occurredAtUtc);

    private static DateTime Moment(int minuteOffset) =>
        new DateTime(2026, 4, 1, 10, 0, 0, DateTimeKind.Utc).AddMinutes(minuteOffset);
}
