using System.Reflection;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Task #13 changes only indexes, so keep the generated migration honest: it should drop the
/// superseded single-column timestamp index and create the three query-shaped indexes.
/// </summary>
public sealed class AuditLogIndexMigrationTests
{
    private const string MigrationName = "AddAuditLogQueryIndexes";

    [Fact]
    public void Migration_OnlyReplacesTheAuditEntryQueryIndexes()
    {
        var operations = InvokeMigration("Up");

        Assert.All(operations, operation => Assert.True(
            operation is CreateIndexOperation or DropIndexOperation,
            $"Unexpected migration operation {operation.GetType().Name}."));

        var drop = Assert.Single(operations.OfType<DropIndexOperation>());
        Assert.Equal("IX_AuditEntries_OccurredAtUtc", drop.Name);
        Assert.Equal("AuditEntries", drop.Table);

        var creates = operations.OfType<CreateIndexOperation>()
            .ToDictionary(operation => operation.Name);
        Assert.Equal(3, creates.Count);

        AssertIndex(
            creates["IX_AuditEntries_OccurredAtUtc_Id"],
            ["OccurredAtUtc", "Id"],
            [true, true]);
        AssertIndex(
            creates["IX_AuditEntries_Action_OccurredAtUtc_Id"],
            ["Action", "OccurredAtUtc", "Id"],
            [false, true, true]);
        AssertIndex(
            creates["IX_AuditEntries_EntityType_OccurredAtUtc_Id"],
            ["EntityType", "OccurredAtUtc", "Id"],
            [false, true, true]);
    }

    [Fact]
    public void Migration_DownRestoresTheSupersededIndex()
    {
        var operations = InvokeMigration("Down");

        Assert.All(operations, operation => Assert.True(
            operation is CreateIndexOperation or DropIndexOperation,
            $"Unexpected migration operation {operation.GetType().Name}."));

        var drops = operations.OfType<DropIndexOperation>()
            .ToDictionary(operation => operation.Name);
        Assert.Equal(3, drops.Count);
        Assert.Equal("AuditEntries", drops["IX_AuditEntries_Action_OccurredAtUtc_Id"].Table);
        Assert.Equal("AuditEntries", drops["IX_AuditEntries_EntityType_OccurredAtUtc_Id"].Table);
        Assert.Equal("AuditEntries", drops["IX_AuditEntries_OccurredAtUtc_Id"].Table);

        var create = Assert.Single(operations.OfType<CreateIndexOperation>());
        Assert.Equal("IX_AuditEntries_OccurredAtUtc", create.Name);
        Assert.Equal("AuditEntries", create.Table);
        Assert.Equal(["OccurredAtUtc"], create.Columns);
        Assert.False(create.IsUnique);
        Assert.Null(create.Filter);
        // EF 10 encodes "all descending" as an empty array; null/empty must both be interpreted.
        var descending = create.IsDescending switch
        {
            null => Enumerable.Repeat(false, create.Columns.Length).ToArray(),
            { Length: 0 } => Enumerable.Repeat(true, create.Columns.Length).ToArray(),
            var values => values
        };
        Assert.Equal([false], descending);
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

    private static void AssertIndex(
        CreateIndexOperation operation, string[] columns, bool[] descending)
    {
        Assert.Equal("AuditEntries", operation.Table);
        Assert.False(operation.IsUnique);
        Assert.Equal(columns, operation.Columns);
        // EF 10 encodes "all descending" as an empty array in generated index operations.
        var actual = operation.IsDescending switch
        {
            null => Enumerable.Repeat(false, columns.Length).ToArray(),
            { Length: 0 } => Enumerable.Repeat(true, columns.Length).ToArray(),
            var values => values
        };
        Assert.Equal(descending, actual);
        Assert.Null(operation.Filter);
    }
}
