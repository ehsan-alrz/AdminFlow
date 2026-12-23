namespace AdminFlow.Domain.Auditing;

public sealed class AuditEntry
{
    public const int ActorEmailMaxLength = 256;
    public const int ActionMaxLength = 100;
    public const int EntityTypeMaxLength = 100;
    public const int SummaryMaxLength = 1000;

    public Guid Id { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public Guid ActorUserId { get; private set; }
    public string ActorEmail { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string ActionNormalized { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public string EntityTypeNormalized { get; private set; } = string.Empty;
    public Guid EntityId { get; private set; }
    public string Summary { get; private set; } = string.Empty;

    private AuditEntry() { }

    public static AuditEntry Create(
        Guid actorUserId,
        string actorEmail,
        string action,
        string entityType,
        Guid entityId,
        string summary,
        DateTime? occurredAtUtc = null)
    {
        if (actorUserId == Guid.Empty)
            throw new ArgumentException("Audit actor is required.", nameof(actorUserId));

        if (entityId == Guid.Empty)
            throw new ArgumentException("Audit entity is required.", nameof(entityId));

        var normalizedEmail = RequireText(
            actorEmail, ActorEmailMaxLength, "Audit actor email", nameof(actorEmail));
        var normalizedAction = RequireText(
            action, ActionMaxLength, "Audit action", nameof(action));
        var normalizedEntityType = RequireText(
            entityType, EntityTypeMaxLength, "Audit entity type", nameof(entityType));
        var normalizedSummary = RequireText(
            summary, SummaryMaxLength, "Audit summary", nameof(summary));

        var occurredAt = occurredAtUtc ?? DateTime.UtcNow;

        if (occurredAt.Kind != DateTimeKind.Utc)
            throw new ArgumentException(
                "Audit timestamp must be UTC.", nameof(occurredAtUtc));

        return new AuditEntry
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = occurredAt,
            ActorUserId = actorUserId,
            ActorEmail = normalizedEmail,
            Action = normalizedAction,
            ActionNormalized = normalizedAction.ToLowerInvariant(),
            EntityType = normalizedEntityType,
            EntityTypeNormalized = normalizedEntityType.ToLowerInvariant(),
            EntityId = entityId,
            Summary = normalizedSummary
        };
    }

    private static string RequireText(
        string value, int maxLength, string label, string parameterName)
    {
        var normalized = value?.Trim() ?? string.Empty;

        if (normalized.Length == 0)
            throw new ArgumentException($"{label} is required.", parameterName);

        if (normalized.Length > maxLength)
            throw new ArgumentException(
                $"{label} must be {maxLength} characters or fewer.", parameterName);

        return normalized;
    }
}
