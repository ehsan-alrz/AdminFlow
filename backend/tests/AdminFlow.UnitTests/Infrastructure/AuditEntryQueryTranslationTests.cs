using System.Data.Common;
using System.Text.RegularExpressions;
using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Task #14's normalized filters and paging must run in the database, not in memory. SQLite
/// exercises the real relational execution path and records command order; the SQL Server query
/// checks the production SQL shape (normalized equality predicates and OFFSET/FETCH paging).
/// </summary>
public sealed class AuditEntryQueryTranslationTests
{
    [Fact]
    public async Task ListAsync_RunsCountThenFilteredPagedSqlOnARelationalProvider()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var capture = new CommandCaptureInterceptor();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(capture)
            .Options;
        await using var context = new AppDbContext(options);
        await context.Database.EnsureCreatedAsync();
        var repository = new AuditEntryRepository(context);
        var actorId = Guid.NewGuid();
        await repository.AddAsync(New(actorId, "User.Created", "User", "Third match", 3));
        await repository.AddAsync(New(actorId, "User.Created", "User", "Second match", 2));
        await repository.AddAsync(New(actorId, "User.Created", "User", "First match", 1));
        await repository.AddAsync(New(actorId, "User.Created", "Department", "Other entity", 4));
        await repository.AddAsync(New(actorId, "User.Updated", "User", "Other action", 5));
        capture.Commands.Clear();

        var page = await repository.ListAsync(new AuditLogQuery(
            Page: 3, PageSize: 1, Action: " USER.CREATED ", EntityType: " USER "));

        Assert.Equal(new[] { "First match" }, page.Items.Select(entry => entry.Summary));
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, capture.Commands.Count);

        var countSql = NormalizeSql(capture.Commands[0]);
        Assert.Contains("COUNT(*)", countSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("FROM \"AuditEntries\"", countSql);
        Assert.Matches(@"""ActionNormalized"" = @\w+", countSql);
        Assert.Matches(@"""EntityTypeNormalized"" = @\w+", countSql);
        Assert.DoesNotContain("lower(", countSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ORDER BY", countSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LIMIT", countSql, StringComparison.OrdinalIgnoreCase);

        var pageSql = NormalizeSql(capture.Commands[1]);
        Assert.Matches(@"""ActionNormalized"" = @\w+", pageSql);
        Assert.Matches(@"""EntityTypeNormalized"" = @\w+", pageSql);
        Assert.DoesNotContain("lower(", pageSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY \"OccurredAtUtc\" DESC, \"Id\" DESC", pageSql);
        Assert.Matches(@"LIMIT @\w+ OFFSET @\w+", pageSql);

        capture.Commands.Clear();
        var pastEnd = await repository.ListAsync(new AuditLogQuery(
            Page: 4, PageSize: 1, Action: " USER.CREATED ", EntityType: " USER "));

        Assert.Empty(pastEnd.Items);
        Assert.Equal(3, pastEnd.TotalCount);
        var countOnlySql = NormalizeSql(Assert.Single(capture.Commands));
        Assert.Contains("COUNT(*)", countOnlySql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LIMIT", countOnlySql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SqlServer_TranslatesNormalizedFiltersOrderingAndPagingToSql()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=.;Database=AdminFlowTranslationOnly;Trusted_Connection=True;")
            .Options;
        using var context = new AppDbContext(options);
        var repository = new AuditEntryRepository(context);

        var actionOnly = NormalizeSql(repository.BuildPagedQuery(new AuditLogQuery(
                Page: 2, PageSize: 25, Action: " USER.CREATED "))
            .ToQueryString());
        Assert.Matches(@"\[ActionNormalized\] = (N'user\.created'|@\w+)", actionOnly);
        Assert.DoesNotContain("[EntityTypeNormalized] =", actionOnly);
        Assert.DoesNotContain("LOWER(", actionOnly, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("N'user.created'", actionOnly);
        Assert.Contains("ORDER BY [OccurredAtUtc] DESC, [Id] DESC", actionOnly);
        Assert.Matches(@"OFFSET @\w+ ROWS FETCH NEXT @\w+ ROWS ONLY", actionOnly);

        var entityOnly = NormalizeSql(repository.BuildPagedQuery(new AuditLogQuery(
                Page: 2, PageSize: 25, EntityType: " USER "))
            .ToQueryString());
        Assert.Matches(@"\[EntityTypeNormalized\] = (N'user'|@\w+)", entityOnly);
        Assert.DoesNotContain("[ActionNormalized] =", entityOnly);
        Assert.DoesNotContain("LOWER(", entityOnly, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("N'user'", entityOnly);

        var combined = NormalizeSql(repository.BuildPagedQuery(new AuditLogQuery(
                Page: 2, PageSize: 25, Action: " USER.CREATED ", EntityType: " USER "))
            .ToQueryString());
        Assert.Matches(@"\[ActionNormalized\] = (N'user\.created'|@\w+)", combined);
        Assert.Matches(@"\[EntityTypeNormalized\] = (N'user'|@\w+)", combined);
        Assert.DoesNotContain("LOWER(", combined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("N'user.created'", combined);
        Assert.Contains("N'user'", combined);
        Assert.Contains("ORDER BY [OccurredAtUtc] DESC, [Id] DESC", combined);
        Assert.Matches(@"OFFSET @\w+ ROWS FETCH NEXT @\w+ ROWS ONLY", combined);

        var defaultSql = NormalizeSql(repository.BuildPagedQuery(new AuditLogQuery(Page: 2)).ToQueryString());
        Assert.DoesNotContain("WHERE", defaultSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LOWER(", defaultSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("[ActionNormalized] =", defaultSql);
        Assert.DoesNotContain("[EntityTypeNormalized] =", defaultSql);
        Assert.Contains("ORDER BY [OccurredAtUtc] DESC, [Id] DESC", defaultSql);
        Assert.Matches(@"OFFSET @\w+ ROWS FETCH NEXT @\w+ ROWS ONLY", defaultSql);
    }

    private static string NormalizeSql(string sql)
    {
        var collapsed = Regex.Replace(sql, @"\s+", " ").Trim();
        // Alias qualifiers are an EF formatting detail; assert the semantic query shape instead.
        return Regex.Replace(collapsed, @"(""[^""]+""|\[[^\]]+\])\.", "");
    }

    private static AuditEntry New(
        Guid actorId, string action, string entityType, string summary, int minuteOffset) =>
        AuditEntry.Create(
            actorId,
            "admin@example.com",
            action,
            entityType,
            Guid.NewGuid(),
            summary,
            new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(minuteOffset));

    private sealed class CommandCaptureInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
