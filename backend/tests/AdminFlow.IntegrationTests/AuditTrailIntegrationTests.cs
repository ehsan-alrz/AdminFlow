using System.Globalization;
using System.Net;
using System.Text.Json;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Authorization;

namespace AdminFlow.IntegrationTests;

public sealed class AuditTrailIntegrationTests
{
    [Fact]
    public async Task SystemAdmin_mutations_are_audited_once_each_newest_first_in_utc()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var admin = await app.LoginAsAdminAsync();
        var adminId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);

        using var createDepartment = await admin.PostAsJsonAsync("/api/departments",
            new { name = "Operations", code = "OPS" });
        Assert.Equal(HttpStatusCode.Created, createDepartment.StatusCode);
        var departmentId = await ReadIdAsync(createDepartment);

        const string targetEmail = "target@integration.test";
        const string targetPassword = "Targ3tPassw0rd!";

        using var createUser = await admin.PostAsJsonAsync("/api/users", new
        {
            email = targetEmail,
            fullName = "Target User",
            password = targetPassword,
            role = Roles.Employee,
            departmentId
        });
        Assert.Equal(HttpStatusCode.Created, createUser.StatusCode);
        var userId = await ReadIdAsync(createUser);

        using var updateUser = await admin.PutAsJsonAsync($"/api/users/{userId}", new
        {
            fullName = "Target User Renamed",
            role = Roles.Auditor,
            departmentId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, updateUser.StatusCode);

        using var deactivateUser = await admin.PostAsync($"/api/users/{userId}/deactivate", null);
        Assert.Equal(HttpStatusCode.OK, deactivateUser.StatusCode);

        using var createTransaction = await admin.PostAsJsonAsync("/api/transactions", new
        {
            subject = "Integration transaction",
            body = "Created through the real HTTP pipeline."
        });
        Assert.Equal(HttpStatusCode.Created, createTransaction.StatusCode);
        var transactionId = await ReadIdAsync(createTransaction);

        using var approveTransaction = await admin.PostAsync(
            $"/api/transactions/{transactionId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approveTransaction.StatusCode);

        var (raw, page) = await GetAuditLogsAsync(admin);
        var entries = Items(page);
        Assert.False(
            raw.Contains(targetPassword, StringComparison.Ordinal),
            "Audit log responses must never contain user passwords.");
        Assert.Equal(1, page.GetProperty("page").GetInt32());
        Assert.Equal(25, page.GetProperty("pageSize").GetInt32());
        Assert.Equal(1, page.GetProperty("totalPages").GetInt32());

        var expected = new HashSet<(string Action, string EntityType, Guid EntityId)>
        {
            (AuditActions.TransactionApproved, AuditEntityTypes.Transaction, transactionId),
            (AuditActions.TransactionCreated, AuditEntityTypes.Transaction, transactionId),
            (AuditActions.UserDeactivated, AuditEntityTypes.User, userId),
            (AuditActions.UserUpdated, AuditEntityTypes.User, userId),
            (AuditActions.UserCreated, AuditEntityTypes.User, userId),
            (AuditActions.DepartmentCreated, AuditEntityTypes.Department, departmentId),
        };

        Assert.Equal(expected.Count, entries.Length);
        Assert.Equal(expected.Count, page.GetProperty("totalCount").GetInt32());

        // Newest-first means timestamps are non-increasing. Entries recorded within the
        // same clock tick may come back in any order (the production tie-break is by id),
        // so the multiset of entries is checked independently of those ties.
        var seen = new HashSet<(string Action, string EntityType, Guid EntityId)>();
        var previousTimestamp = DateTime.MaxValue;
        foreach (var entry in entries)
        {
            AssertEntryShape(entry);
            var action = entry.GetProperty("action").GetString() ?? string.Empty;
            var entityType = entry.GetProperty("entityType").GetString() ?? string.Empty;
            var entityId = entry.GetProperty("entityId").GetGuid();
            var key = (action, entityType, entityId);

            Assert.True(expected.Contains(key), $"Unexpected audit entry {action} {entityType} {entityId}.");
            Assert.True(seen.Add(key), $"Duplicate audit entry {action} {entityType} {entityId}.");
            Assert.Equal(adminId, entry.GetProperty("actorUserId").GetGuid());
            Assert.Equal(AdminFlowApiFactory.AdminEmail, entry.GetProperty("actorEmail").GetString());
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("summary").GetString()));

            var occurredRaw = entry.GetProperty("occurredAtUtc").GetString();
            Assert.NotNull(occurredRaw);
            Assert.EndsWith("Z", occurredRaw!, StringComparison.Ordinal);
            var occurredAt = DateTime.Parse(
                occurredRaw!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            Assert.Equal(DateTimeKind.Utc, occurredAt.Kind);
            Assert.True(
                occurredAt <= previousTimestamp,
                "Audit entries must be ordered newest first.");
            previousTimestamp = occurredAt;
        }

        Assert.Equal(expected.Count, seen.Count);
    }

    [Fact]
    public async Task Failed_and_forbidden_mutations_write_no_audit_entries()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var admin = await app.LoginAsAdminAsync();
        var adminId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);
        var departmentId = await app.SeedDepartmentAsync("Finance", "FIN");
        var (_, existingEmail, _) = await app.CreateUserAsync(
            Roles.Employee, departmentId, "existing@integration.test");
        using var employee = await app.LoginAsync(
            existingEmail, AdminFlowApiFactory.DefaultUserPassword);

        var failures = new (string Label, Func<Task<HttpResponseMessage>> Send, HttpStatusCode Expected)[]
        {
            ("user validation", () => admin.PostAsJsonAsync("/api/users", new
            {
                email = "",
                fullName = "",
                password = "",
                role = Roles.Auditor,
                departmentId = (Guid?)null
            }), HttpStatusCode.BadRequest),
            ("duplicate email", () => admin.PostAsJsonAsync("/api/users", new
            {
                email = existingEmail,
                fullName = "Duplicate User",
                password = "DuplicatePassw0rd!",
                role = Roles.Auditor,
                departmentId = (Guid?)null
            }), HttpStatusCode.Conflict),
            ("unknown user deactivate", () => admin.PostAsync(
                $"/api/users/{Guid.NewGuid()}/deactivate", null), HttpStatusCode.NotFound),
            ("self deactivation", () => admin.PostAsync(
                $"/api/users/{adminId}/deactivate", null), HttpStatusCode.Conflict),
            ("department validation", () => admin.PostAsJsonAsync("/api/departments",
                new { name = "", code = "" }), HttpStatusCode.BadRequest),
            ("duplicate department code", () => admin.PostAsJsonAsync("/api/departments",
                new { name = "Other Finance", code = "FIN" }), HttpStatusCode.Conflict),
            ("unknown department deactivate", () => admin.PostAsync(
                $"/api/departments/{Guid.NewGuid()}/deactivate", null), HttpStatusCode.NotFound),
            ("transaction validation", () => admin.PostAsJsonAsync("/api/transactions",
                new { subject = "", body = "Body" }), HttpStatusCode.BadRequest),
            ("unknown transaction approve", () => admin.PostAsync(
                $"/api/transactions/{Guid.NewGuid()}/approve", null), HttpStatusCode.NotFound),
            ("employee user create", () => employee.PostAsJsonAsync("/api/users", new
            {
                email = "blocked@integration.test",
                fullName = "Blocked User",
                password = "BlockedPassw0rd!",
                role = Roles.Auditor,
                departmentId = (Guid?)null
            }), HttpStatusCode.Forbidden),
            ("employee department create", () => employee.PostAsJsonAsync("/api/departments",
                new { name = "Blocked Department", code = "BLK2" }), HttpStatusCode.Forbidden),
        };

        foreach (var (label, send, expected) in failures)
        {
            using var response = await send();
            Assert.True(
                response.StatusCode == expected,
                $"{label}: expected {(int)expected} {expected}, got {(int)response.StatusCode} {response.StatusCode}.");
        }

        var (_, page) = await GetAuditLogsAsync(admin);
        Assert.Empty(Items(page));
        Assert.Equal(0, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, page.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task Audit_log_entries_never_include_user_passwords()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var admin = await app.LoginAsAdminAsync();

        const string password = "Sup3rSecret!Passw0rd";
        using var created = await admin.PostAsJsonAsync("/api/users", new
        {
            email = "secret-holder@integration.test",
            fullName = "Secret Holder",
            password,
            role = Roles.Auditor,
            departmentId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var (raw, page) = await GetAuditLogsAsync(admin);
        var entry = Assert.Single(Items(page));
        AssertEntryShape(entry);
        Assert.Equal(AuditActions.UserCreated, entry.GetProperty("action").GetString());
        Assert.False(raw.Contains(password, StringComparison.Ordinal));
        Assert.False(raw.Contains("password", StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] ExpectedEntryProperties =
    [
        "id",
        "occurredAtUtc",
        "actorUserId",
        "actorEmail",
        "action",
        "entityType",
        "entityId",
        "summary"
    ];

    private static void AssertEntryShape(JsonElement entry)
    {
        var actual = entry
            .EnumerateObject()
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var expected = ExpectedEntryProperties
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(expected, actual);
    }

    private static async Task<Guid> ReadIdAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

    private static readonly string[] ExpectedPageProperties =
    [
        "items",
        "page",
        "pageSize",
        "totalCount",
        "totalPages"
    ];

    private static JsonElement[] Items(JsonElement page) =>
        page.GetProperty("items")
            .EnumerateArray()
            .Select(element => element.Clone())
            .ToArray();

    private static async Task<(string Raw, JsonElement Page)> GetAuditLogsAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/audit-logs");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var raw = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(raw);
        var page = document.RootElement.Clone();

        var actual = page
            .EnumerateObject()
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var expected = ExpectedPageProperties
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected, actual);
        Assert.Equal(JsonValueKind.Array, page.GetProperty("items").ValueKind);

        return (raw, page);
    }
}
