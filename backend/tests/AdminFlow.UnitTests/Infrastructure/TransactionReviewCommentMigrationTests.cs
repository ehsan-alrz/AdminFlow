using System.Reflection;
using AdminFlow.Domain.Transactions;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Task #16 adds an optional comment to append-only review decisions and must be
/// reversible without backfilling existing review rows.
/// </summary>
public sealed class TransactionReviewCommentMigrationTests
{
    private const string MigrationName = "AddTransactionReviewComment";

    [Fact]
    public void Migration_AddsOptionalCommentColumnWithoutBackfill()
    {
        var operations = InvokeMigration("Up").ToList();

        var addColumn = Assert.Single(operations);
        Assert.IsType<AddColumnOperation>(addColumn);
        var column = (AddColumnOperation)addColumn;
        Assert.Equal("TransactionReviews", column.Table);
        Assert.Equal(nameof(TransactionReview.Comment), column.Name);
        Assert.Equal(typeof(string), column.ClrType);
        Assert.Equal("nvarchar(1000)", column.ColumnType);
        Assert.Equal(TransactionReview.CommentMaxLength, column.MaxLength);
        Assert.True(column.IsNullable);
    }

    [Fact]
    public void Migration_DownDropsCommentColumn()
    {
        var operations = InvokeMigration("Down").ToList();

        var dropColumn = Assert.Single(operations);
        Assert.IsType<DropColumnOperation>(dropColumn);
        var column = (DropColumnOperation)dropColumn;
        Assert.Equal("TransactionReviews", column.Table);
        Assert.Equal(nameof(TransactionReview.Comment), column.Name);
    }

    private static IReadOnlyList<MigrationOperation> InvokeMigration(string method)
    {
        var migrationType = typeof(AppDbContext).Assembly.GetTypes()
            .SingleOrDefault(type => type.Name == MigrationName);
        Assert.NotNull(migrationType);

        var migration = (Migration)Activator.CreateInstance(migrationType!)!;
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        migrationType!.GetMethod(
                method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(migration, [builder]);

        return builder.Operations.ToList();
    }
}
