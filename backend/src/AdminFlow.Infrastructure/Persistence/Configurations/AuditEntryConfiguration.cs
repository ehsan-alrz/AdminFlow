using AdminFlow.Domain.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AdminFlow.Infrastructure.Persistence.Configurations;

public class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.OccurredAtUtc)
            .IsRequired()
            .HasColumnType("datetime2");

        builder.Property(entry => entry.ActorUserId)
            .IsRequired();

        builder.Property(entry => entry.ActorEmail)
            .IsRequired()
            .HasMaxLength(AuditEntry.ActorEmailMaxLength);

        builder.Property(entry => entry.Action)
            .IsRequired()
            .HasMaxLength(AuditEntry.ActionMaxLength);

        builder.Property(entry => entry.ActionNormalized)
            .IsRequired()
            .HasMaxLength(AuditEntry.ActionMaxLength);

        builder.Property(entry => entry.EntityType)
            .IsRequired()
            .HasMaxLength(AuditEntry.EntityTypeMaxLength);

        builder.Property(entry => entry.EntityTypeNormalized)
            .IsRequired()
            .HasMaxLength(AuditEntry.EntityTypeMaxLength);

        builder.Property(entry => entry.EntityId)
            .IsRequired();

        builder.Property(entry => entry.Summary)
            .IsRequired()
            .HasMaxLength(AuditEntry.SummaryMaxLength);

        builder.HasIndex(entry => entry.ActorUserId);

        builder.HasIndex(entry => new { entry.OccurredAtUtc, entry.Id })
            .HasDatabaseName("IX_AuditEntries_OccurredAtUtc_Id")
            .IsDescending(true, true);

        builder.HasIndex(entry => new { entry.ActionNormalized, entry.OccurredAtUtc, entry.Id })
            .HasDatabaseName("IX_AuditEntries_ActionNormalized_OccurredAtUtc_Id")
            .IsDescending(false, true, true)
            .IncludeProperties(entry => new { entry.EntityTypeNormalized });

        builder.HasIndex(entry => new { entry.EntityTypeNormalized, entry.OccurredAtUtc, entry.Id })
            .HasDatabaseName("IX_AuditEntries_EntityTypeNormalized_OccurredAtUtc_Id")
            .IsDescending(false, true, true)
            .IncludeProperties(entry => new { entry.ActionNormalized });
    }
}
