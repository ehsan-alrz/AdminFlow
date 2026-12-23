using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;

namespace AdminFlow.UnitTests.Application;

public class AuditWriterTests
{
    private readonly FakeAuditRepository _repository = new();
    private readonly AuditWriter _writer;

    public AuditWriterTests()
    {
        _writer = new AuditWriter(_repository);
    }

    [Fact]
    public async Task Record_CreatesAndPersistsTheEntryForTheActor()
    {
        var actor = new AuditActor(Guid.NewGuid(), "admin@example.com");
        var entityId = Guid.NewGuid();

        await _writer.RecordAsync(
            actor,
            AuditActions.DepartmentCreated,
            AuditEntityTypes.Department,
            entityId,
            "Created department 'Finance' (FIN).");

        var entry = Assert.Single(_repository.Added);
        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(actor.UserId, entry.ActorUserId);
        Assert.Equal(actor.Email, entry.ActorEmail);
        Assert.Equal(AuditActions.DepartmentCreated, entry.Action);
        Assert.Equal(AuditEntityTypes.Department, entry.EntityType);
        Assert.Equal(entityId, entry.EntityId);
        Assert.Equal("Created department 'Finance' (FIN).", entry.Summary);
        Assert.Equal(DateTimeKind.Utc, entry.OccurredAtUtc.Kind);
    }

    private sealed class FakeAuditRepository : IAuditRepository
    {
        public List<AuditEntry> Added { get; } = [];

        public Task<AuditLogPage> ListAsync(
            AuditLogQuery query, CancellationToken ct = default) =>
            Task.FromResult(new AuditLogPage(Added, Added.Count));

        public Task AddAsync(AuditEntry entry, CancellationToken ct = default)
        {
            Added.Add(entry);
            return Task.CompletedTask;
        }
    }
}
