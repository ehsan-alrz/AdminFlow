using System.Reflection;
using AdminFlow.Domain.Transactions;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Task #15 adds the current workflow step plus append-only review history and must
/// backfill existing transactions before the fixed approval chain is enforced.
/// </summary>
public sealed class TransactionWorkflowMigrationTests
{
    private const string MigrationName = "AddFixedApprovalWorkflow";

    [Fact]
    public void Migration_AddsStepColumnBackfillsRowsAndCreatesReviewHistory()
    {
        var operations = InvokeMigration("Up").ToList();

        Assert.All(operations, operation => Assert.True(
            operation is AddColumnOperation or SqlOperation or CreateTableOperation
                or CreateIndexOperation,
            $"Unexpected migration operation {operation.GetType().Name}."));

        var addColumn = Assert.Single(operations.OfType<AddColumnOperation>());
        Assert.Equal("Transactions", addColumn.Table);
        Assert.Equal(nameof(Transaction.CurrentStep), addColumn.Name);
        Assert.True(addColumn.IsNullable);
        Assert.Equal("nvarchar(40)", addColumn.ColumnType);
        Assert.Equal(TransactionReview.StepMaxLength, addColumn.MaxLength);
        Assert.Equal(typeof(string), addColumn.ClrType);

        var backfill = Assert.Single(operations.OfType<SqlOperation>());
        Assert.Contains("UPDATE [Transactions]", backfill.Sql);
        Assert.Contains("[CurrentStep] = CASE", backfill.Sql);
        Assert.Contains("[Status] = N'Submitted'", backfill.Sql);
        Assert.Contains("[DepartmentId] IS NOT NULL", backfill.Sql);
        Assert.Contains("N'DepartmentManagerReview'", backfill.Sql);
        Assert.Contains("N'SystemAdminApproval'", backfill.Sql);
        Assert.Contains("ELSE NULL", backfill.Sql);
        Assert.True(
            operations.IndexOf(backfill) > operations.IndexOf(addColumn),
            "Backfill must run after the CurrentStep column is added.");

        var table = Assert.Single(operations.OfType<CreateTableOperation>());
        Assert.Equal("TransactionReviews", table.Name);
        var columns = table.Columns.ToDictionary(column => column.Name);
        Assert.Equal(
            new[]
            {
                "Decision",
                "Id",
                "ReviewedAtUtc",
                "ReviewerUserId",
                "Step",
                "TransactionId"
            },
            columns.Keys.OrderBy(name => name, StringComparer.Ordinal));
        Assert.NotNull(table.PrimaryKey);
        Assert.Contains(nameof(TransactionReview.Id), table.PrimaryKey!.Columns);

        var step = columns[nameof(TransactionReview.Step)];
        Assert.False(step.IsNullable);
        Assert.Equal("nvarchar(40)", step.ColumnType);
        Assert.Equal(TransactionReview.StepMaxLength, step.MaxLength);

        var decision = columns[nameof(TransactionReview.Decision)];
        Assert.False(decision.IsNullable);
        Assert.Equal("nvarchar(20)", decision.ColumnType);
        Assert.Equal(TransactionReview.DecisionMaxLength, decision.MaxLength);

        Assert.False(columns[nameof(TransactionReview.TransactionId)].IsNullable);
        Assert.Equal(typeof(Guid), columns[nameof(TransactionReview.TransactionId)].ClrType);
        Assert.False(columns[nameof(TransactionReview.ReviewerUserId)].IsNullable);
        Assert.Equal(typeof(Guid), columns[nameof(TransactionReview.ReviewerUserId)].ClrType);
        Assert.False(columns[nameof(TransactionReview.ReviewedAtUtc)].IsNullable);
        Assert.Equal("datetime2", columns[nameof(TransactionReview.ReviewedAtUtc)].ColumnType);

        var foreignKey = Assert.Single(table.ForeignKeys);
        Assert.Equal("TransactionReviews", foreignKey.Table);
        Assert.Equal(new[] { nameof(TransactionReview.TransactionId) }, foreignKey.Columns);
        Assert.Equal("Transactions", foreignKey.PrincipalTable);
        Assert.Equal(new[] { "Id" }, foreignKey.PrincipalColumns);
        Assert.Equal(ReferentialAction.Restrict, foreignKey.OnDelete);

        var index = Assert.Single(operations.OfType<CreateIndexOperation>());
        Assert.Equal("TransactionReviews", index.Table);
        Assert.Equal(
            new[]
            {
                nameof(TransactionReview.TransactionId),
                nameof(TransactionReview.ReviewedAtUtc)
            },
            index.Columns);
        Assert.False(index.IsUnique);
        Assert.Null(index.Filter);
    }

    [Fact]
    public void Migration_DownDropsReviewHistoryAndCurrentStep()
    {
        var operations = InvokeMigration("Down").ToList();

        Assert.All(operations, operation => Assert.True(
            operation is DropTableOperation or DropColumnOperation,
            $"Unexpected migration operation {operation.GetType().Name}."));
        Assert.Empty(operations.OfType<SqlOperation>());

        var dropTable = Assert.Single(operations.OfType<DropTableOperation>());
        Assert.Equal("TransactionReviews", dropTable.Name);

        var dropColumn = Assert.Single(operations.OfType<DropColumnOperation>());
        Assert.Equal("Transactions", dropColumn.Table);
        Assert.Equal(nameof(Transaction.CurrentStep), dropColumn.Name);
    }

    [Fact]
    public void Model_HasNoPendingChangesAgainstTheMigrationSnapshot()
    {
        var sqlOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=.;Database=AdminFlowModelOnly;Trusted_Connection=True;")
            .Options;
        using var context = new AppDbContext(sqlOptions);

        Assert.False(context.Database.HasPendingModelChanges());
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
