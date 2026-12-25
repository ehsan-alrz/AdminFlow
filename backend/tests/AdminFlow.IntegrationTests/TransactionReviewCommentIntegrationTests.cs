using System.Net;
using System.Text.Json;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Authorization;

namespace AdminFlow.IntegrationTests;

public sealed class TransactionReviewCommentIntegrationTests
{
    [Fact]
    public async Task ApproveWithComment_ThenEmptyJsonBody_PersistsAndReturnsChronologicalComments()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var departmentId = await app.SeedDepartmentAsync();
        var (managerId, managerEmail, managerPassword) =
            await app.CreateUserAsync(Roles.DepartmentManager, departmentId);
        var (_, employeeEmail, employeePassword) =
            await app.CreateUserAsync(Roles.Employee, departmentId);
        using var employee = await app.LoginAsync(employeeEmail, employeePassword);
        using var manager = await app.LoginAsync(managerEmail, managerPassword);
        using var admin = await app.LoginAsAdminAsync();
        var adminId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);

        using var created = await employee.PostAsJsonAsync("/api/transactions",
            new { subject = "Commented request", body = "Please review." });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        using var managerApproved = await manager.PostAsJsonAsync(
            $"/api/transactions/{id}/approve",
            new { comment = "  Looks good.\nProceed to admin.  " });
        Assert.Equal(HttpStatusCode.OK, managerApproved.StatusCode);
        var managerApprovedJson = await ReadJsonAsync(managerApproved);
        var firstReview = Assert.Single(
            managerApprovedJson.GetProperty("reviewHistory").EnumerateArray());
        Assert.Equal("DepartmentManagerReview", firstReview.GetProperty("step").GetString());
        Assert.Equal("Approved", firstReview.GetProperty("decision").GetString());
        Assert.Equal(managerId, firstReview.GetProperty("reviewerUserId").GetGuid());
        Assert.Equal("Looks good.\nProceed to admin.", firstReview.GetProperty("comment").GetString());

        using var list = await employee.GetAsync("/api/transactions");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var listed = (await ReadJsonAsync(list)).EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == id);
        Assert.False(listed.TryGetProperty("comment", out _));
        Assert.False(listed.TryGetProperty("reviewHistory", out _));

        var inboxRow = Assert.Single(await ReadInboxAsync(admin),
            row => row.GetProperty("id").GetGuid() == id);
        Assert.False(inboxRow.TryGetProperty("comment", out _));
        Assert.False(inboxRow.TryGetProperty("reviewHistory", out _));

        using var adminApproved = await admin.PostAsJsonAsync(
            $"/api/transactions/{id}/approve", new { });
        Assert.Equal(HttpStatusCode.OK, adminApproved.StatusCode);
        var adminApprovedJson = await ReadJsonAsync(adminApproved);
        Assert.Equal("Approved", adminApprovedJson.GetProperty("status").GetString());
        var history = adminApprovedJson.GetProperty("reviewHistory").EnumerateArray().ToArray();
        Assert.Equal(2, history.Length);
        Assert.Equal("DepartmentManagerReview", history[0].GetProperty("step").GetString());
        Assert.Equal("Looks good.\nProceed to admin.", history[0].GetProperty("comment").GetString());
        Assert.Equal("SystemAdminApproval", history[1].GetProperty("step").GetString());
        Assert.Equal(adminId, history[1].GetProperty("reviewerUserId").GetGuid());
        Assert.Equal(JsonValueKind.Null, history[1].GetProperty("comment").ValueKind);

        using var again = await admin.PostAsJsonAsync(
            $"/api/transactions/{id}/approve", new { comment = "Should not be stored." });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        using var detail = await employee.GetAsync($"/api/transactions/{id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var detailJson = await ReadJsonAsync(detail);
        var detailHistory = detailJson.GetProperty("reviewHistory").EnumerateArray().ToArray();
        Assert.Equal(2, detailHistory.Length);
        Assert.Equal(
            "Looks good.\nProceed to admin.",
            detailHistory[0].GetProperty("comment").GetString());
        Assert.Equal(JsonValueKind.Null, detailHistory[1].GetProperty("comment").ValueKind);
        Assert.DoesNotContain(
            "Should not be stored.",
            detailJson.GetRawText());
    }

    [Fact]
    public async Task RejectWithComment_PersistsTrimmedCommentAndKeepsAuditSummaryUnchanged()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var departmentId = await app.SeedDepartmentAsync();
        var (managerId, managerEmail, managerPassword) =
            await app.CreateUserAsync(Roles.DepartmentManager, departmentId);
        var (_, employeeEmail, employeePassword) =
            await app.CreateUserAsync(Roles.Employee, departmentId);
        using var employee = await app.LoginAsync(employeeEmail, employeePassword);
        using var manager = await app.LoginAsync(managerEmail, managerPassword);
        using var admin = await app.LoginAsAdminAsync();
        const string subject = "Rejected comment request";

        using var created = await employee.PostAsJsonAsync("/api/transactions",
            new { subject, body = "Please review." });
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        using var rejected = await manager.PostAsJsonAsync(
            $"/api/transactions/{id}/reject", new { comment = "  Missing receipt.  " });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var rejectedJson = await ReadJsonAsync(rejected);
        Assert.Equal("Rejected", rejectedJson.GetProperty("status").GetString());
        var review = Assert.Single(rejectedJson.GetProperty("reviewHistory").EnumerateArray());
        Assert.Equal("DepartmentManagerReview", review.GetProperty("step").GetString());
        Assert.Equal("Rejected", review.GetProperty("decision").GetString());
        Assert.Equal(managerId, review.GetProperty("reviewerUserId").GetGuid());
        Assert.Equal("Missing receipt.", review.GetProperty("comment").GetString());

        using var detail = await employee.GetAsync($"/api/transactions/{id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var persisted = Assert.Single(
            (await ReadJsonAsync(detail)).GetProperty("reviewHistory").EnumerateArray());
        Assert.Equal("Missing receipt.", persisted.GetProperty("comment").GetString());

        var rejections = await ReadAuditEntriesAsync(
            admin, $"/api/audit-logs?action={AuditActions.TransactionRejected}&pageSize=50");
        var entry = Assert.Single(rejections, item => item.GetProperty("entityId").GetGuid() == id);
        Assert.Equal(managerId, entry.GetProperty("actorUserId").GetGuid());
        Assert.Equal($"Rejected transaction '{subject}'.", entry.GetProperty("summary").GetString());
    }

    [Fact]
    public async Task ApproveWithBlankComment_StoresNullComment()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var admin = await app.LoginAsAdminAsync();

        using var created = await admin.PostAsJsonAsync("/api/transactions",
            new { subject = "Blank comment request", body = "No department." });
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        using var approved = await admin.PostAsJsonAsync(
            $"/api/transactions/{id}/approve", new { comment = " \t\r\n " });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var review = Assert.Single(
            (await ReadJsonAsync(approved)).GetProperty("reviewHistory").EnumerateArray());
        Assert.Equal("Approved", review.GetProperty("decision").GetString());
        Assert.Equal(JsonValueKind.Null, review.GetProperty("comment").ValueKind);
    }

    [Fact]
    public async Task ApproveWithOverlongComment_ReturnsBadRequestAndKeepsTransactionPending()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var departmentId = await app.SeedDepartmentAsync();
        var (_, managerEmail, managerPassword) =
            await app.CreateUserAsync(Roles.DepartmentManager, departmentId);
        var (_, employeeEmail, employeePassword) =
            await app.CreateUserAsync(Roles.Employee, departmentId);
        using var employee = await app.LoginAsync(employeeEmail, employeePassword);
        using var manager = await app.LoginAsync(managerEmail, managerPassword);

        using var created = await employee.PostAsJsonAsync("/api/transactions",
            new { subject = "Overlong comment request", body = "Please review." });
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();
        var comment = new string('a', 1001);

        using var rejectedByValidation = await manager.PostAsJsonAsync(
            $"/api/transactions/{id}/approve", new { comment });
        Assert.Equal(HttpStatusCode.BadRequest, rejectedByValidation.StatusCode);
        var error = await ReadJsonAsync(rejectedByValidation);
        Assert.Contains("1000", error.GetProperty("message").GetString());

        using var detail = await manager.GetAsync($"/api/transactions/{id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var detailJson = await ReadJsonAsync(detail);
        Assert.Equal("Submitted", detailJson.GetProperty("status").GetString());
        Assert.Equal("DepartmentManagerReview", detailJson.GetProperty("currentStep").GetString());
        Assert.Equal(0, detailJson.GetProperty("reviewHistory").GetArrayLength());
        Assert.Contains(
            await ReadInboxAsync(manager),
            row => row.GetProperty("id").GetGuid() == id);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<JsonElement[]> ReadInboxAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/transactions/inbox");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadJsonAsync(response)).EnumerateArray()
            .Select(item => item.Clone())
            .ToArray();
    }

    private static async Task<JsonElement[]> ReadAuditEntriesAsync(
        HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await ReadJsonAsync(response);
        return page.GetProperty("items").EnumerateArray()
            .Select(item => item.Clone())
            .ToArray();
    }
}
