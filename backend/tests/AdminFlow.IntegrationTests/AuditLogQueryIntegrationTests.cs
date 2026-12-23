using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Authorization;

namespace AdminFlow.IntegrationTests;

public sealed class AuditLogQueryIntegrationTests
{
    private static readonly DateTime BaseTime = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Paged_requests_are_newest_first_non_overlapping_and_echo_the_requested_page()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var actorId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);
        await app.SeedAuditEntriesAsync(
            Entry(actorId, AuditActions.UserCreated, AuditEntityTypes.User, "Entry 1", 1),
            Entry(actorId, AuditActions.UserCreated, AuditEntityTypes.User, "Entry 2", 2),
            Entry(actorId, AuditActions.UserCreated, AuditEntityTypes.User, "Entry 3", 3),
            Entry(actorId, AuditActions.UserCreated, AuditEntityTypes.User, "Entry 4", 4),
            Entry(actorId, AuditActions.UserCreated, AuditEntityTypes.User, "Entry 5", 5));
        using var admin = await app.LoginAsAdminAsync();

        var page1 = await GetPageAsync(admin, "/api/audit-logs?page=1&pageSize=2");
        var page2 = await GetPageAsync(admin, "/api/audit-logs?page=2&pageSize=2");
        var page3 = await GetPageAsync(admin, "/api/audit-logs?page=3&pageSize=2");
        var beyond = await GetPageAsync(admin, "/api/audit-logs?page=4&pageSize=2");
        var huge = await GetPageAsync(admin, "/api/audit-logs?page=2147483647&pageSize=100");

        AssertCounts(page1, page: 1, pageSize: 2, totalCount: 5, totalPages: 3);
        AssertCounts(page2, page: 2, pageSize: 2, totalCount: 5, totalPages: 3);
        AssertCounts(page3, page: 3, pageSize: 2, totalCount: 5, totalPages: 3);
        AssertCounts(beyond, page: 4, pageSize: 2, totalCount: 5, totalPages: 3);
        AssertCounts(huge, page: int.MaxValue, pageSize: 100, totalCount: 5, totalPages: 1);

        Assert.Equal(new[] { "Entry 5", "Entry 4" }, Summaries(page1));
        Assert.Equal(new[] { "Entry 3", "Entry 2" }, Summaries(page2));
        Assert.Equal(new[] { "Entry 1" }, Summaries(page3));
        Assert.Empty(Items(beyond));
        Assert.Empty(Items(huge));

        var ids = EntryIds(page1).Concat(EntryIds(page2)).Concat(EntryIds(page3)).ToArray();
        Assert.Equal(5, ids.Length);
        Assert.Equal(5, ids.Distinct().Count());

        var timestamps = Items(page1)
            .Concat(Items(page2))
            .Concat(Items(page3))
            .Select(item => item.GetProperty("occurredAtUtc"))
            .ToArray();
        Assert.All(timestamps, timestamp =>
        {
            var raw = timestamp.GetString();
            Assert.NotNull(raw);
            Assert.EndsWith("Z", raw!, StringComparison.Ordinal);
        });
        var parsed = timestamps
            .Select(timestamp => DateTime.Parse(
                timestamp.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind))
            .ToArray();
        Assert.True(parsed.Zip(parsed.Skip(1), (newer, older) => newer >= older).All(ok => ok));
    }

    [Fact]
    public async Task Omitted_paging_uses_page_1_and_page_size_25()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var actorId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);
        await app.SeedAuditEntriesAsync(Enumerable.Range(1, 30)
            .Select(index => Entry(
                actorId, AuditActions.UserCreated, AuditEntityTypes.User, $"Entry {index}", index))
            .ToArray());
        using var admin = await app.LoginAsAdminAsync();

        var first = await GetPageAsync(admin, "/api/audit-logs");
        var second = await GetPageAsync(admin, "/api/audit-logs?page=2");
        var blank = await GetPageAsync(
            admin, "/api/audit-logs?page=&pageSize=&action=&entityType=");

        AssertCounts(first, page: 1, pageSize: 25, totalCount: 30, totalPages: 2);
        Assert.Equal(25, Items(first).Length);
        Assert.Equal("Entry 30", Summaries(first).First());
        Assert.Equal("Entry 6", Summaries(first).Last());

        AssertCounts(second, page: 2, pageSize: 25, totalCount: 30, totalPages: 2);
        Assert.Equal(
            new[] { "Entry 5", "Entry 4", "Entry 3", "Entry 2", "Entry 1" },
            Summaries(second));

        AssertCounts(blank, page: 1, pageSize: 25, totalCount: 30, totalPages: 2);
        Assert.Equal(25, Items(blank).Length);
    }

    [Fact]
    public async Task Filters_are_exact_case_insensitive_trimmed_and_combined_before_paging()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var actorId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);
        await app.SeedAuditEntriesAsync(
            Entry(actorId, AuditActions.UserCreated, AuditEntityTypes.User, "User created 1", 1),
            Entry(actorId, AuditActions.UserCreated, AuditEntityTypes.User, "User created 2", 2),
            Entry(actorId, AuditActions.UserUpdated, AuditEntityTypes.User, "User updated", 3),
            Entry(actorId, AuditActions.DepartmentCreated, AuditEntityTypes.Department, "Department created", 4),
            Entry(actorId, AuditActions.TransactionApproved, AuditEntityTypes.Transaction, "Transaction approved 1", 5),
            Entry(actorId, AuditActions.TransactionApproved, AuditEntityTypes.Transaction, "Transaction approved 2", 6));
        using var admin = await app.LoginAsAdminAsync();

        var byAction = await GetPageAsync(admin, "/api/audit-logs?action=USER.CREATED");
        AssertCounts(byAction, page: 1, pageSize: 25, totalCount: 2, totalPages: 1);
        Assert.Equal(new[] { "User created 2", "User created 1" }, Summaries(byAction));
        Assert.All(Items(byAction), item =>
            Assert.Equal(AuditActions.UserCreated, item.GetProperty("action").GetString()));

        var byEntityType = await GetPageAsync(admin, "/api/audit-logs?entityType=user");
        AssertCounts(byEntityType, page: 1, pageSize: 25, totalCount: 3, totalPages: 1);
        Assert.Equal(
            new[] { "User updated", "User created 2", "User created 1" },
            Summaries(byEntityType));

        var combined = await GetPageAsync(
            admin, "/api/audit-logs?action=%20user.created%20&entityType=%20USER%20");
        AssertCounts(combined, page: 1, pageSize: 25, totalCount: 2, totalPages: 1);
        Assert.Equal(new[] { "User created 2", "User created 1" }, Summaries(combined));

        var filteredSecondPage = await GetPageAsync(
            admin, "/api/audit-logs?action=transaction.approved&page=2&pageSize=1");
        AssertCounts(filteredSecondPage, page: 2, pageSize: 1, totalCount: 2, totalPages: 2);
        Assert.Equal(new[] { "Transaction approved 1" }, Summaries(filteredSecondPage));
        var filteredBeyond = await GetPageAsync(
            admin, "/api/audit-logs?action=transaction.approved&page=3&pageSize=1");
        AssertCounts(filteredBeyond, page: 3, pageSize: 1, totalCount: 2, totalPages: 2);
        Assert.Empty(Items(filteredBeyond));

        var partial = await GetPageAsync(admin, "/api/audit-logs?action=user");
        AssertCounts(partial, page: 1, pageSize: 25, totalCount: 0, totalPages: 0);
        Assert.Empty(Items(partial));

        var blank = await GetPageAsync(admin, "/api/audit-logs?action=%20%20&entityType=");
        AssertCounts(blank, page: 1, pageSize: 25, totalCount: 6, totalPages: 1);
        Assert.Equal(6, Items(blank).Length);
    }

    [Theory]
    [InlineData("/api/audit-logs?page=0")]
    [InlineData("/api/audit-logs?page=-1")]
    [InlineData("/api/audit-logs?pageSize=0")]
    [InlineData("/api/audit-logs?pageSize=-2")]
    [InlineData("/api/audit-logs?pageSize=101")]
    public async Task Out_of_range_paging_query_returns_400_with_a_message(string path)
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var admin = await app.LoginAsAdminAsync();

        using var response = await admin.GetAsync(path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
    }

    [Theory]
    [InlineData("/api/audit-logs?page=abc")]
    [InlineData("/api/audit-logs?pageSize=1.5")]
    public async Task Non_numeric_paging_query_returns_400_with_a_message(string path)
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var admin = await app.LoginAsAdminAsync();

        using var response = await admin.GetAsync(path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task Paged_audit_log_query_keeps_existing_role_permissions()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var departmentId = await app.SeedDepartmentAsync();
        using var anonymous = app.CreateHttpsClient();
        using var employee = await app.CreateClientAsAsync(Roles.Employee, departmentId);
        using var auditor = await app.CreateClientAsAsync(Roles.Auditor);
        using var admin = await app.LoginAsAdminAsync();
        const string path = "/api/audit-logs?page=1&pageSize=5&action=user.created&entityType=User";

        using var anonymousResponse = await anonymous.GetAsync(path);
        using var employeeResponse = await employee.GetAsync(path);
        using var auditorResponse = await auditor.GetAsync(path);
        using var adminResponse = await admin.GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, employeeResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, auditorResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);
        var adminBody = await adminResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(5, adminBody.GetProperty("pageSize").GetInt32());
        Assert.Equal(0, adminBody.GetProperty("totalCount").GetInt32());
    }

    private static AuditEntry Entry(
        Guid actorId, string action, string entityType, string summary, int minuteOffset) =>
        AuditEntry.Create(
            actorId,
            AdminFlowApiFactory.AdminEmail,
            action,
            entityType,
            Guid.NewGuid(),
            summary,
            BaseTime.AddMinutes(minuteOffset));

    private static async Task<JsonElement> GetPageAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();

        var actual = page
            .EnumerateObject()
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var expected = new[] { "items", "page", "pageSize", "totalCount", "totalPages" }
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected, actual);
        Assert.Equal(JsonValueKind.Array, page.GetProperty("items").ValueKind);

        return page;
    }

    private static void AssertCounts(
        JsonElement dto, int page, int pageSize, int totalCount, int totalPages)
    {
        Assert.Equal(page, dto.GetProperty("page").GetInt32());
        Assert.Equal(pageSize, dto.GetProperty("pageSize").GetInt32());
        Assert.Equal(totalCount, dto.GetProperty("totalCount").GetInt32());
        Assert.Equal(totalPages, dto.GetProperty("totalPages").GetInt32());
    }

    private static JsonElement[] Items(JsonElement page) =>
        page.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.Clone())
            .ToArray();

    private static string[] Summaries(JsonElement page) =>
        Items(page).Select(item => item.GetProperty("summary").GetString()!).ToArray();

    private static string[] EntryIds(JsonElement page) =>
        Items(page).Select(item => item.GetProperty("id").GetString()!).ToArray();
}
