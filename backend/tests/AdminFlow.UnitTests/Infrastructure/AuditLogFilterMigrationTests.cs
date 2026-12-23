using System.Reflection;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Task #14 replaces the Task #13 filtered indexes with normalized filter columns and indexes,
/// and must backfill existing audit rows before those indexes become the query path.
/// </summary>
public sealed class AuditLogFilterMigrationTests
{
    private const string MigrationName = "AddAuditLogNormalizedFilters";

    [Fact]
    public void Migration_AddsBackfillsAndReplacesIndexesInOrder()
    {
        var operations = InvokeMigration("Up");

        Assert.All(operations, operation => Assert.True(
            operation is AddColumnOperation or SqlOperation or DropIndexOperation or CreateIndexOperation,
            $"Unexpected migration operation {operation.GetType().Name}."));

        var additions = operations.OfType<AddColumnOperation>()
            .ToDictionary(operation => operation.Name);
        Assert.Equal(2, additions.Count);
        AssertNormalizedColumn(additions["ActionNormalized"]);
        AssertNormalizedColumn(additions["EntityTypeNormalized"]);

        var backfill = Assert.Single(operations.OfType<SqlOperation>());
        Assert.Contains("UPDATE [AuditEntries]", backfill.Sql);
        Assert.Contains("[ActionNormalized] = LOWER([Action])", backfill.Sql);
        Assert.Contains("[EntityTypeNormalized] = LOWER([EntityType])", backfill.Sql);

        var sqlIndex = operations.ToList().IndexOf(backfill);
        var addIndexes = operations
            .Select((operation, index) => (operation, index))
            .Where(item => item.operation is AddColumnOperation)
            .Select(item => item.index)
            .ToArray();
        Assert.All(addIndexes, index => Assert.True(
            index < sqlIndex, "Backfill must run after the normalized columns are added."));

        var indexOperations = operations
            .Select((operation, index) => (operation, index))
            .Where(item => item.operation is DropIndexOperation or CreateIndexOperation)
            .ToArray();
        Assert.Equal(4, indexOperations.Length);
        Assert.All(indexOperations, item => Assert.True(
            item.index > sqlIndex, "Backfill must run before the filtered indexes are replaced."));

        var drops = operations.OfType<DropIndexOperation>()
            .Select(operation => operation.Name)
            .ToArray();
        Assert.Equal(
            [
                "IX_AuditEntries_Action_OccurredAtUtc_Id",
                "IX_AuditEntries_EntityType_OccurredAtUtc_Id"
            ],
            drops.OrderBy(name => name, StringComparer.Ordinal));

        var creates = operations.OfType<CreateIndexOperation>()
            .ToDictionary(operation => operation.Name);
        Assert.Equal(2, creates.Count);
        AssertIndex(
            creates["IX_AuditEntries_ActionNormalized_OccurredAtUtc_Id"],
            ["ActionNormalized", "OccurredAtUtc", "Id"],
            [false, true, true],
            ["EntityTypeNormalized"]);
        AssertIndex(
            creates["IX_AuditEntries_EntityTypeNormalized_OccurredAtUtc_Id"],
            ["EntityTypeNormalized", "OccurredAtUtc", "Id"],
            [false, true, true],
            ["ActionNormalized"]);
    }

    [Fact]
    public void Migration_DownDropsNormalizedColumnsAndRestoresTask13FilteredIndexes()
    {
        var operations = InvokeMigration("Down");

        Assert.All(operations, operation => Assert.True(
            operation is DropColumnOperation or DropIndexOperation or CreateIndexOperation,
            $"Unexpected migration operation {operation.GetType().Name}."));
        Assert.Empty(operations.OfType<SqlOperation>());

        var droppedColumns = operations.OfType<DropColumnOperation>()
            .Select(operation => operation.Name)
            .ToArray();
        Assert.Equal(
            ["ActionNormalized", "EntityTypeNormalized"],
            droppedColumns.OrderBy(name => name, StringComparer.Ordinal));

        var drops = operations.OfType<DropIndexOperation>()
            .Select(operation => operation.Name)
            .ToArray();
        Assert.Equal(
            [
                "IX_AuditEntries_ActionNormalized_OccurredAtUtc_Id",
                "IX_AuditEntries_EntityTypeNormalized_OccurredAtUtc_Id"
            ],
            drops.OrderBy(name => name, StringComparer.Ordinal));

        var creates = operations.OfType<CreateIndexOperation>()
            .ToDictionary(operation => operation.Name);
        Assert.Equal(2, creates.Count);
        var dropIndexPositions = operations
            .Select((operation, index) => (operation, index))
            .Where(item => item.operation is DropIndexOperation)
            .Select(item => item.index)
            .ToArray();
        var dropColumnPositions = operations
            .Select((operation, index) => (operation, index))
            .Where(item => item.operation is DropColumnOperation)
            .Select(item => item.index)
            .ToArray();
        var createIndexPositions = operations
            .Select((operation, index) => (operation, index))
            .Where(item => item.operation is CreateIndexOperation)
            .Select(item => item.index)
            .ToArray();
        Assert.True(
            dropIndexPositions.Max() < dropColumnPositions.Min(),
            "Normalized indexes must be dropped before their columns.");
        Assert.True(
            dropColumnPositions.Max() < createIndexPositions.Min(),
            "Task #13 indexes must be restored after the normalized columns are dropped.");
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

    private static void AssertNormalizedColumn(AddColumnOperation operation)
    {
        Assert.Equal("AuditEntries", operation.Table);
        Assert.Equal(typeof(string), operation.ClrType);
        Assert.Equal("nvarchar(100)", operation.ColumnType);
        Assert.Equal(100, operation.MaxLength);
        Assert.False(operation.IsNullable);
        // Existing rows get a temporary empty value before the LOWER() backfill runs.
        Assert.Equal(string.Empty, operation.DefaultValue);
    }

    private static void AssertIndex(
        CreateIndexOperation operation,
        string[] columns,
        bool[] descending,
        string[]? includes = null)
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

        var annotation = operation.GetAnnotations()
            .SingleOrDefault(item => item.Name == "SqlServer:Include");
        if (includes is null)
        {
            Assert.Null(annotation);
        }
        else
        {
            Assert.NotNull(annotation);
            Assert.Equal(includes, Assert.IsType<string[]>(annotation!.Value));
        }
    }
}
