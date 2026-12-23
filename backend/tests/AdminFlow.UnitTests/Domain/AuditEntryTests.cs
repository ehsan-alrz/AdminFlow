using AdminFlow.Domain.Auditing;

namespace AdminFlow.UnitTests.Domain;

public class AuditEntryTests
{
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly Guid EntityId = Guid.NewGuid();
    private static readonly DateTime Timestamp =
        new(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc);

    [Fact]
    public void Create_WithValidFields_TrimsTextAndStoresTheUtcTimestamp()
    {
        var entry = Create(
            actorEmail: "  admin@example.com ",
            action: $"  {AuditActions.UserCreated} ",
            entityType: " User ",
            summary: "  Created user 'ada@example.com'.  ");

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(ActorId, entry.ActorUserId);
        Assert.Equal("admin@example.com", entry.ActorEmail);
        Assert.Equal(AuditActions.UserCreated, entry.Action);
        Assert.Equal(AuditEntityTypes.User, entry.EntityType);
        Assert.Equal(EntityId, entry.EntityId);
        Assert.Equal("Created user 'ada@example.com'.", entry.Summary);
        Assert.Equal(Timestamp, entry.OccurredAtUtc);
        Assert.Equal(DateTimeKind.Utc, entry.OccurredAtUtc.Kind);
    }

    [Fact]
    public void Create_NormalizesFilterColumnsToLowercase()
    {
        var entry = Create(action: "  User.Created  ", entityType: "  USER  ");

        Assert.Equal("User.Created", entry.Action);
        Assert.Equal("USER", entry.EntityType);
        Assert.Equal("user.created", entry.ActionNormalized);
        Assert.Equal("user", entry.EntityTypeNormalized);
    }

    [Fact]
    public void Create_WithoutTimestamp_UsesUtcNow()
    {
        var before = DateTime.UtcNow;

        var entry = AuditEntry.Create(
            ActorId,
            "admin@example.com",
            AuditActions.UserCreated,
            AuditEntityTypes.User,
            EntityId,
            "Created user 'ada@example.com'.",
            occurredAtUtc: null);

        Assert.Equal(DateTimeKind.Utc, entry.OccurredAtUtc.Kind);
        Assert.InRange(entry.OccurredAtUtc, before, DateTime.UtcNow);
    }

    [Fact]
    public void Create_WithoutActor_Throws()
    {
        Assert.Throws<ArgumentException>(() => Create(actorUserId: Guid.Empty));
    }

    [Fact]
    public void Create_WithoutEntity_Throws()
    {
        Assert.Throws<ArgumentException>(() => Create(entityId: Guid.Empty));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankActorEmail_Throws(string actorEmail)
    {
        Assert.Throws<ArgumentException>(() => Create(actorEmail: actorEmail));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankAction_Throws(string action)
    {
        Assert.Throws<ArgumentException>(() => Create(action: action));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankEntityType_Throws(string entityType)
    {
        Assert.Throws<ArgumentException>(() => Create(entityType: entityType));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankSummary_Throws(string summary)
    {
        Assert.Throws<ArgumentException>(() => Create(summary: summary));
    }

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public void Create_WithNonUtcTimestamp_Throws(DateTimeKind kind)
    {
        var timestamp = DateTime.SpecifyKind(Timestamp, kind);

        Assert.Throws<ArgumentException>(() => Create(occurredAtUtc: timestamp));
    }

    [Fact]
    public void Create_WithOverlongActorEmail_Throws()
    {
        var actorEmail = $"{new string('a', AuditEntry.ActorEmailMaxLength)}@example.com";

        Assert.Throws<ArgumentException>(() => Create(actorEmail: actorEmail));
    }

    [Fact]
    public void Create_WithOverlongAction_Throws()
    {
        var action = new string('a', AuditEntry.ActionMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Create(action: action));
    }

    [Fact]
    public void Create_WithOverlongEntityType_Throws()
    {
        var entityType = new string('a', AuditEntry.EntityTypeMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Create(entityType: entityType));
    }

    [Fact]
    public void Create_WithOverlongSummary_Throws()
    {
        var summary = new string('a', AuditEntry.SummaryMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Create(summary: summary));
    }

    [Fact]
    public void ActionConstants_KeepTheirWireValues()
    {
        Assert.Equal(
            [
                "user.created",
                "user.updated",
                "user.activated",
                "user.deactivated",
                "department.created",
                "department.updated",
                "department.activated",
                "department.deactivated",
                "transaction.created",
                "transaction.approved",
                "transaction.rejected"
            ],
            new[]
            {
                AuditActions.UserCreated,
                AuditActions.UserUpdated,
                AuditActions.UserActivated,
                AuditActions.UserDeactivated,
                AuditActions.DepartmentCreated,
                AuditActions.DepartmentUpdated,
                AuditActions.DepartmentActivated,
                AuditActions.DepartmentDeactivated,
                AuditActions.TransactionCreated,
                AuditActions.TransactionApproved,
                AuditActions.TransactionRejected
            });
    }

    private static AuditEntry Create(
        Guid? actorUserId = null,
        string actorEmail = "admin@example.com",
        string action = AuditActions.UserCreated,
        string entityType = AuditEntityTypes.User,
        Guid? entityId = null,
        string summary = "Created user 'ada@example.com'.",
        DateTime? occurredAtUtc = null)
    {
        return AuditEntry.Create(
            actorUserId ?? ActorId,
            actorEmail,
            action,
            entityType,
            entityId ?? EntityId,
            summary,
            occurredAtUtc ?? Timestamp);
    }
}
