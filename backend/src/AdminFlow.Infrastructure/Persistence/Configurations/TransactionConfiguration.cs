using AdminFlow.Domain.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AdminFlow.Infrastructure.Persistence.Configurations;

public class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("Transactions");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.Subject)
            .IsRequired()
            .HasMaxLength(Transaction.SubjectMaxLength);

        builder.Property(t => t.Body)
            .IsRequired()
            .HasMaxLength(Transaction.BodyMaxLength);

        builder.Property(t => t.Status)
            .IsRequired()
            .HasMaxLength(20)
            .HasConversion<string>();

        builder.Property(t => t.CreatedByUserId)
            .IsRequired();

        builder.Property(t => t.DepartmentId);

        builder.Property(t => t.CurrentStep)
            .HasConversion<string>()
            .HasMaxLength(TransactionReview.StepMaxLength);

        builder.Property(t => t.RowVersion)
            .IsRowVersion();

        builder.HasIndex(t => new { t.CreatedByUserId, t.CreatedAtUtc });
        builder.HasIndex(t => new { t.DepartmentId, t.CreatedAtUtc });
    }
}
