using AdminFlow.Domain.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AdminFlow.Infrastructure.Persistence.Configurations;

public class TransactionReviewConfiguration : IEntityTypeConfiguration<TransactionReview>
{
    public void Configure(EntityTypeBuilder<TransactionReview> builder)
    {
        builder.ToTable("TransactionReviews");

        builder.HasKey(review => review.Id);

        builder.Property(review => review.TransactionId)
            .IsRequired();

        builder.Property(review => review.Step)
            .IsRequired()
            .HasMaxLength(TransactionReview.StepMaxLength)
            .HasConversion<string>();

        builder.Property(review => review.Decision)
            .IsRequired()
            .HasMaxLength(TransactionReview.DecisionMaxLength)
            .HasConversion<string>();

        builder.Property(review => review.ReviewerUserId)
            .IsRequired();

        builder.Property(review => review.ReviewedAtUtc)
            .IsRequired();

        builder.Property(review => review.Comment)
            .HasMaxLength(TransactionReview.CommentMaxLength);

        builder.HasOne<Transaction>()
            .WithMany()
            .HasForeignKey(review => review.TransactionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(review => new { review.TransactionId, review.ReviewedAtUtc });
    }
}
