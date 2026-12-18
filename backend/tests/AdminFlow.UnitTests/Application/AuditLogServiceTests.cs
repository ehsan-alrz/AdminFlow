using System.Text.Json;
using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;

namespace AdminFlow.UnitTests.Application;

public class AuditLogServiceTests
{
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly Guid EntityId = Guid.NewGuid();
    private readonly FakeAuditRepository _repository = new();
    private readonly AuditLogService _service;

    public AuditLogServiceTests()
    {
        _service = new AuditLogService(_repository);
    }

    [Fact]
    public async Task List_ReturnsNewestFirstAndMapsEveryField()
    {
        var oldest = Entry(Moment(1), "Oldest");
        var newest = Entry(Moment(3), "Newest");
        var middle = Entry(Moment(2), "Middle");
        _repository.Seed(oldest, newest, middle);

        var entries = await _service.ListAsync();

        Assert.Equal(
            new[] { "Newest", "Middle", "Oldest" },
            entries.Select(entry => entry.Summary));
        var first = entries[0];
        Assert.Equal(newest.Id, first.Id);
        Assert.Equal(newest.OccurredAtUtc, first.OccurredAtUtc);
        Assert.Equal(ActorId, first.ActorUserId);
        Assert.Equal("admin@example.com", first.ActorEmail);
        Assert.Equal(AuditActions.UserCreated, first.Action);
        Assert.Equal(AuditEntityTypes.User, first.EntityType);
        Assert.Equal(EntityId, first.EntityId);
    }

    [Fact]
    public async Task List_WhenTheStoredTimestampHasNoKind_ReturnsItAsUtc()
    {
        var entry = Entry(Moment(1), "Timestamp");
        StampOccurredAt(
            entry, DateTime.SpecifyKind(entry.OccurredAtUtc, DateTimeKind.Unspecified));
        _repository.Seed(entry);

        var entries = await _service.ListAsync();

        var occurredAt = Assert.Single(entries).OccurredAtUtc;
        Assert.Equal(DateTimeKind.Utc, occurredAt.Kind);
        Assert.EndsWith("Z\"", JsonSerializer.Serialize(occurredAt));
    }

    [Fact]
    public async Task List_WhenEmpty_ReturnsAnEmptyList()
    {
        Assert.Empty(await _service.ListAsync());
    }

    private static AuditEntry Entry(DateTime occurredAtUtc, string summary) =>
        AuditEntry.Create(
            ActorId,
            "admin@example.com",
            AuditActions.UserCreated,
            AuditEntityTypes.User,
            EntityId,
            summary,
            occurredAtUtc);

    private static DateTime Moment(int minuteOffset) =>
        new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc).AddMinutes(minuteOffset);

    private static void StampOccurredAt(AuditEntry entry, DateTime value) =>
        typeof(AuditEntry)
            .GetProperty(nameof(AuditEntry.OccurredAtUtc))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(entry, [value]);

    private sealed class FakeAuditRepository : IAuditRepository
    {
        private readonly List<AuditEntry> _entries = [];

        public void Seed(params AuditEntry[] entries) => _entries.AddRange(entries);

        public Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>(_entries.ToList());

        public Task AddAsync(AuditEntry entry, CancellationToken ct = default)
        {
            _entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
