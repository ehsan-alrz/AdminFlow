using System.Net;
using System.Text.Json;
using AdminFlow.Domain.Authorization;

namespace AdminFlow.IntegrationTests;

public sealed class AuthorizationTests
{
    [Theory]
    [InlineData("/api/auth/me")]
    [InlineData("/api/users")]
    [InlineData("/api/departments")]
    [InlineData("/api/audit-logs")]
    public async Task Anonymous_requests_to_protected_endpoints_return_401(string path)
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var client = app.CreateHttpsClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_valid_credentials_authenticates_subsequent_requests()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var client = app.CreateHttpsClient();

        using var rejected = await client.PostAsJsonAsync("/api/auth/login",
            new { email = AdminFlowApiFactory.AdminEmail, password = "WrongPassw0rd!" });
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        using var anonymousMe = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousMe.StatusCode);

        using var accepted = await client.PostAsJsonAsync("/api/auth/login",
            new { email = AdminFlowApiFactory.AdminEmail, password = AdminFlowApiFactory.AdminPassword });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var body = await me.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(AdminFlowApiFactory.AdminEmail, body.GetProperty("email").GetString());
        Assert.Contains(
            Roles.SystemAdmin,
            body.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
    }

    [Fact]
    public async Task Employee_is_forbidden_from_management_and_audit_endpoints()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var departmentId = await app.SeedDepartmentAsync();
        var (targetUserId, _, _) = await app.CreateUserAsync(Roles.Auditor);
        using var employee = await app.CreateClientAsAsync(Roles.Employee, departmentId);
        using var admin = await app.LoginAsAdminAsync();

        var attempts = new (string Label, Func<Task<HttpResponseMessage>> Send)[]
        {
            ("GET /api/users", () => employee.GetAsync("/api/users")),
            ("POST /api/users", () => employee.PostAsJsonAsync("/api/users", new
            {
                email = "blocked@integration.test",
                fullName = "Blocked User",
                password = "BlockedPassw0rd!",
                role = Roles.Auditor,
                departmentId = (Guid?)null
            })),
            ("PUT /api/users/{id}", () => employee.PutAsJsonAsync($"/api/users/{targetUserId}",
                new { fullName = "Blocked Rename", role = Roles.Auditor, departmentId = (Guid?)null })),
            ("POST /api/users/{id}/activate", () => employee.PostAsync($"/api/users/{targetUserId}/activate", null)),
            ("POST /api/users/{id}/deactivate", () => employee.PostAsync($"/api/users/{targetUserId}/deactivate", null)),
            ("POST /api/departments", () => employee.PostAsJsonAsync("/api/departments",
                new { name = "Blocked Department", code = "BLK" })),
            ("PUT /api/departments/{id}", () => employee.PutAsJsonAsync($"/api/departments/{departmentId}",
                new { name = "Blocked Department", code = "BLK" })),
            ("POST /api/departments/{id}/activate", () => employee.PostAsync($"/api/departments/{departmentId}/activate", null)),
            ("POST /api/departments/{id}/deactivate", () => employee.PostAsync($"/api/departments/{departmentId}/deactivate", null)),
            ("GET /api/audit-logs", () => employee.GetAsync("/api/audit-logs")),
        };

        foreach (var (label, send) in attempts)
        {
            using var response = await send();
            Assert.True(
                response.StatusCode == HttpStatusCode.Forbidden,
                $"{label} returned {(int)response.StatusCode} {response.StatusCode}.");
        }

        using var department = await admin.GetAsync($"/api/departments/{departmentId}");
        Assert.Equal(HttpStatusCode.OK, department.StatusCode);
        var departmentJson = await department.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("OPS", departmentJson.GetProperty("code").GetString());
        Assert.True(departmentJson.GetProperty("isActive").GetBoolean());

        using var target = await admin.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.OK, target.StatusCode);
        var users = await target.Content.ReadFromJsonAsync<JsonElement>();
        var targetSummary = users.EnumerateArray().Single(user => user.GetProperty("id").GetGuid() == targetUserId);
        Assert.True(targetSummary.GetProperty("isActive").GetBoolean());
        Assert.Equal($"{Roles.Auditor} User", targetSummary.GetProperty("fullName").GetString());

        using var audit = await admin.GetAsync("/api/audit-logs");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var entries = await audit.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, entries.GetArrayLength());

        using var departmentsRead = await employee.GetAsync("/api/departments");
        Assert.Equal(HttpStatusCode.OK, departmentsRead.StatusCode);
    }

    [Fact]
    public async Task Auditor_can_read_audit_logs_but_cannot_manage_users_or_departments()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var auditor = await app.CreateClientAsAsync(Roles.Auditor);

        using var audit = await auditor.GetAsync("/api/audit-logs");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);

        using var users = await auditor.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, users.StatusCode);

        using var createUser = await auditor.PostAsJsonAsync("/api/users", new
        {
            email = "auditor-made@integration.test",
            fullName = "Unauthorized User",
            password = "BlockedPassw0rd!",
            role = Roles.Auditor,
            departmentId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.Forbidden, createUser.StatusCode);

        using var createDepartment = await auditor.PostAsJsonAsync("/api/departments",
            new { name = "Unauthorized Department", code = "UNAUTH" });
        Assert.Equal(HttpStatusCode.Forbidden, createDepartment.StatusCode);
    }
}
