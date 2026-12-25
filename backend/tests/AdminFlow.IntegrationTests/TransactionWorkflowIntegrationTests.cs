using System.Net;
using System.Text.Json;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Authorization;

namespace AdminFlow.IntegrationTests;

public sealed class TransactionWorkflowIntegrationTests
{
    [Fact]
    public async Task TwoStepApproval_ManagerThenAdmin_UpdatesInboxHistoryAndAudit()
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
            new { subject = "Two step request", body = "Please approve." });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdJson = await ReadJsonAsync(created);
        var id = createdJson.GetProperty("id").GetGuid();
        Assert.Equal("Submitted", createdJson.GetProperty("status").GetString());
        Assert.Equal("DepartmentManagerReview", createdJson.GetProperty("currentStep").GetString());
        Assert.Equal(Roles.DepartmentManager, createdJson.GetProperty("assignedRole").GetString());
        Assert.Equal(departmentId, createdJson.GetProperty("assignedDepartmentId").GetGuid());
        Assert.Equal(0, createdJson.GetProperty("reviewHistory").GetArrayLength());

        using var employeeList = await employee.GetAsync("/api/transactions");
        Assert.Equal(HttpStatusCode.OK, employeeList.StatusCode);
        var listed = (await ReadJsonAsync(employeeList)).EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == id);
        Assert.Equal("DepartmentManagerReview", listed.GetProperty("currentStep").GetString());
        Assert.Equal(Roles.DepartmentManager, listed.GetProperty("assignedRole").GetString());
        Assert.Equal(departmentId, listed.GetProperty("assignedDepartmentId").GetGuid());
        Assert.False(listed.TryGetProperty("body", out _));
        Assert.False(listed.TryGetProperty("reviewHistory", out _));

        var managerInbox = await ReadInboxAsync(manager);
        var managerRow = Assert.Single(managerInbox, row => row.GetProperty("id").GetGuid() == id);
        Assert.Equal("DepartmentManagerReview", managerRow.GetProperty("currentStep").GetString());
        Assert.Equal(Roles.DepartmentManager, managerRow.GetProperty("assignedRole").GetString());
        Assert.Equal(departmentId, managerRow.GetProperty("assignedDepartmentId").GetGuid());
        Assert.False(managerRow.TryGetProperty("body", out _));
        Assert.False(managerRow.TryGetProperty("reviewHistory", out _));
        Assert.DoesNotContain(
            await ReadInboxAsync(admin),
            row => row.GetProperty("id").GetGuid() == id);

        using var adminAtManagerStep = await admin.PostAsync(
            $"/api/transactions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, adminAtManagerStep.StatusCode);

        using var stepOne = await manager.PostAsync($"/api/transactions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, stepOne.StatusCode);
        var stepOneJson = await ReadJsonAsync(stepOne);
        Assert.Equal("Submitted", stepOneJson.GetProperty("status").GetString());
        Assert.Equal("SystemAdminApproval", stepOneJson.GetProperty("currentStep").GetString());
        Assert.Equal(Roles.SystemAdmin, stepOneJson.GetProperty("assignedRole").GetString());
        Assert.Equal(JsonValueKind.Null, stepOneJson.GetProperty("assignedDepartmentId").ValueKind);
        var firstReview = Assert.Single(stepOneJson.GetProperty("reviewHistory").EnumerateArray());
        Assert.Equal("DepartmentManagerReview", firstReview.GetProperty("step").GetString());
        Assert.Equal("Approved", firstReview.GetProperty("decision").GetString());
        Assert.Equal(managerId, firstReview.GetProperty("reviewerUserId").GetGuid());
        Assert.EndsWith("Z", firstReview.GetProperty("reviewedAtUtc").GetString());

        Assert.DoesNotContain(
            await ReadInboxAsync(manager),
            row => row.GetProperty("id").GetGuid() == id);
        using var managerAtAdminStep = await manager.PostAsync(
            $"/api/transactions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, managerAtAdminStep.StatusCode);
        Assert.Contains(
            await ReadInboxAsync(admin),
            row => row.GetProperty("id").GetGuid() == id &&
                row.GetProperty("currentStep").GetString() == "SystemAdminApproval" &&
                row.GetProperty("assignedRole").GetString() == Roles.SystemAdmin);

        using var stepTwo = await admin.PostAsync($"/api/transactions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, stepTwo.StatusCode);
        var stepTwoJson = await ReadJsonAsync(stepTwo);
        Assert.Equal("Approved", stepTwoJson.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, stepTwoJson.GetProperty("currentStep").ValueKind);
        Assert.Equal(JsonValueKind.Null, stepTwoJson.GetProperty("assignedRole").ValueKind);
        Assert.Equal(JsonValueKind.Null, stepTwoJson.GetProperty("assignedDepartmentId").ValueKind);
        var fullHistory = stepTwoJson.GetProperty("reviewHistory").EnumerateArray().ToArray();
        Assert.Equal(2, fullHistory.Length);
        Assert.Equal("DepartmentManagerReview", fullHistory[0].GetProperty("step").GetString());
        Assert.Equal(managerId, fullHistory[0].GetProperty("reviewerUserId").GetGuid());
        Assert.Equal("SystemAdminApproval", fullHistory[1].GetProperty("step").GetString());
        Assert.Equal("Approved", fullHistory[1].GetProperty("decision").GetString());
        Assert.Equal(adminId, fullHistory[1].GetProperty("reviewerUserId").GetGuid());
        Assert.EndsWith("Z", fullHistory[1].GetProperty("reviewedAtUtc").GetString());

        using var reapprove = await admin.PostAsync($"/api/transactions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, reapprove.StatusCode);

        Assert.DoesNotContain(
            await ReadInboxAsync(admin),
            row => row.GetProperty("id").GetGuid() == id);
        Assert.DoesNotContain(
            await ReadInboxAsync(manager),
            row => row.GetProperty("id").GetGuid() == id);

        using var detail = await employee.GetAsync($"/api/transactions/{id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var detailJson = await ReadJsonAsync(detail);
        Assert.Equal("Approved", detailJson.GetProperty("status").GetString());
        Assert.Equal(2, detailJson.GetProperty("reviewHistory").GetArrayLength());

        var stepApprovals = await ReadAuditEntriesAsync(
            admin, $"/api/audit-logs?action={AuditActions.TransactionStepApproved}&pageSize=50");
        var stepApproval = Assert.Single(
            stepApprovals, entry => entry.GetProperty("entityId").GetGuid() == id);
        Assert.Equal(managerId, stepApproval.GetProperty("actorUserId").GetGuid());
        Assert.Contains("DepartmentManagerReview", stepApproval.GetProperty("summary").GetString());

        var approvals = await ReadAuditEntriesAsync(
            admin, $"/api/audit-logs?action={AuditActions.TransactionApproved}&pageSize=50");
        var finalApproval = Assert.Single(
            approvals, entry => entry.GetProperty("entityId").GetGuid() == id);
        Assert.Equal(adminId, finalApproval.GetProperty("actorUserId").GetGuid());
    }

    [Fact]
    public async Task RejectAtManagerStep_EndsWorkflowAndAuditsRejection()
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

        using var created = await employee.PostAsJsonAsync("/api/transactions",
            new { subject = "Reject at manager", body = "Please review." });
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        using var rejected = await manager.PostAsync($"/api/transactions/{id}/reject", null);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var rejectedJson = await ReadJsonAsync(rejected);
        Assert.Equal("Rejected", rejectedJson.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, rejectedJson.GetProperty("currentStep").ValueKind);
        Assert.Equal(JsonValueKind.Null, rejectedJson.GetProperty("assignedRole").ValueKind);
        var review = Assert.Single(rejectedJson.GetProperty("reviewHistory").EnumerateArray());
        Assert.Equal("DepartmentManagerReview", review.GetProperty("step").GetString());
        Assert.Equal("Rejected", review.GetProperty("decision").GetString());
        Assert.Equal(managerId, review.GetProperty("reviewerUserId").GetGuid());

        Assert.DoesNotContain(
            await ReadInboxAsync(admin),
            row => row.GetProperty("id").GetGuid() == id);
        Assert.DoesNotContain(
            await ReadInboxAsync(manager),
            row => row.GetProperty("id").GetGuid() == id);

        using var again = await manager.PostAsync($"/api/transactions/{id}/reject", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var rejections = await ReadAuditEntriesAsync(
            admin, $"/api/audit-logs?action={AuditActions.TransactionRejected}&pageSize=50");
        var entry = Assert.Single(rejections, item => item.GetProperty("entityId").GetGuid() == id);
        Assert.Equal(managerId, entry.GetProperty("actorUserId").GetGuid());
    }

    [Fact]
    public async Task RejectAtAdminStep_RecordsSecondReview()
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
        using var admin = await app.LoginAsAdminAsync();
        var adminId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);

        using var created = await employee.PostAsJsonAsync("/api/transactions",
            new { subject = "Reject at admin", body = "Please review." });
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        using var stepOne = await manager.PostAsync($"/api/transactions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, stepOne.StatusCode);

        using var rejected = await admin.PostAsync($"/api/transactions/{id}/reject", null);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var rejectedJson = await ReadJsonAsync(rejected);
        Assert.Equal("Rejected", rejectedJson.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, rejectedJson.GetProperty("currentStep").ValueKind);
        var history = rejectedJson.GetProperty("reviewHistory").EnumerateArray().ToArray();
        Assert.Equal(2, history.Length);
        Assert.Equal("DepartmentManagerReview", history[0].GetProperty("step").GetString());
        Assert.Equal("Approved", history[0].GetProperty("decision").GetString());
        Assert.Equal("SystemAdminApproval", history[1].GetProperty("step").GetString());
        Assert.Equal("Rejected", history[1].GetProperty("decision").GetString());
        Assert.Equal(adminId, history[1].GetProperty("reviewerUserId").GetGuid());
    }

    [Fact]
    public async Task AdminCreatedTransactionWithoutDepartment_StartsAtSystemAdminApproval()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var departmentId = await app.SeedDepartmentAsync();
        var (_, managerEmail, managerPassword) =
            await app.CreateUserAsync(Roles.DepartmentManager, departmentId);
        using var manager = await app.LoginAsync(managerEmail, managerPassword);
        using var admin = await app.LoginAsAdminAsync();
        var adminId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);

        using var created = await admin.PostAsJsonAsync("/api/transactions",
            new { subject = "Admin request", body = "No department needed." });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdJson = await ReadJsonAsync(created);
        var id = createdJson.GetProperty("id").GetGuid();
        Assert.Equal("Submitted", createdJson.GetProperty("status").GetString());
        Assert.Equal("SystemAdminApproval", createdJson.GetProperty("currentStep").GetString());
        Assert.Equal(Roles.SystemAdmin, createdJson.GetProperty("assignedRole").GetString());
        Assert.Equal(JsonValueKind.Null, createdJson.GetProperty("assignedDepartmentId").ValueKind);

        Assert.DoesNotContain(
            await ReadInboxAsync(manager),
            row => row.GetProperty("id").GetGuid() == id);
        Assert.Contains(
            await ReadInboxAsync(admin),
            row => row.GetProperty("id").GetGuid() == id);

        using var approved = await admin.PostAsync($"/api/transactions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var approvedJson = await ReadJsonAsync(approved);
        Assert.Equal("Approved", approvedJson.GetProperty("status").GetString());
        var review = Assert.Single(approvedJson.GetProperty("reviewHistory").EnumerateArray());
        Assert.Equal("SystemAdminApproval", review.GetProperty("step").GetString());
        Assert.Equal("Approved", review.GetProperty("decision").GetString());
        Assert.Equal(adminId, review.GetProperty("reviewerUserId").GetGuid());
    }

    [Fact]
    public async Task Inbox_RbacAndAssignmentMatrix_ReturnsOnlyAssignedSteps()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var departmentA = await app.SeedDepartmentAsync("Department A", "DEPA");
        var departmentB = await app.SeedDepartmentAsync("Department B", "DEPB");
        var (managerAId, managerAEmail, managerAPassword) =
            await app.CreateUserAsync(Roles.DepartmentManager, departmentA);
        var (_, managerBEmail, managerBPassword) =
            await app.CreateUserAsync(Roles.DepartmentManager, departmentB);
        var (_, employeeEmail, employeePassword) =
            await app.CreateUserAsync(Roles.Employee, departmentA);
        using var managerA = await app.LoginAsync(managerAEmail, managerAPassword);
        using var managerB = await app.LoginAsync(managerBEmail, managerBPassword);
        using var employee = await app.LoginAsync(employeeEmail, employeePassword);
        using var auditor = await app.CreateClientAsAsync(Roles.Auditor);
        using var admin = await app.LoginAsAdminAsync();
        using var anonymous = app.CreateHttpsClient();

        using var anonymousInbox = await anonymous.GetAsync("/api/transactions/inbox");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousInbox.StatusCode);
        using var employeeInbox = await employee.GetAsync("/api/transactions/inbox");
        Assert.Equal(HttpStatusCode.Forbidden, employeeInbox.StatusCode);
        using var auditorInbox = await auditor.GetAsync("/api/transactions/inbox");
        Assert.Equal(HttpStatusCode.Forbidden, auditorInbox.StatusCode);

        using var created = await employee.PostAsJsonAsync("/api/transactions",
            new { subject = "Department A request", body = "Please approve." });
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        Assert.Contains(await ReadInboxAsync(managerA), row => row.GetProperty("id").GetGuid() == id);
        Assert.DoesNotContain(await ReadInboxAsync(managerB), row => row.GetProperty("id").GetGuid() == id);
        Assert.DoesNotContain(await ReadInboxAsync(admin), row => row.GetProperty("id").GetGuid() == id);

        using var managerBReads = await managerB.GetAsync($"/api/transactions/{id}");
        Assert.Equal(HttpStatusCode.NotFound, managerBReads.StatusCode);
        using var managerBApproves = await managerB.PostAsync(
            $"/api/transactions/{id}/approve", null);
        Assert.Equal(HttpStatusCode.NotFound, managerBApproves.StatusCode);

        var ownOldDepartmentId = await app.SeedTransactionAsync(managerAId, departmentB);
        using var managerAApprovesOld = await managerA.PostAsync(
            $"/api/transactions/{ownOldDepartmentId}/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, managerAApprovesOld.StatusCode);

        using var adminCreated = await admin.PostAsJsonAsync("/api/transactions",
            new { subject = "No department", body = "Admin request." });
        var adminCreatedId = (await ReadJsonAsync(adminCreated)).GetProperty("id").GetGuid();
        Assert.DoesNotContain(
            await ReadInboxAsync(managerA),
            row => row.GetProperty("id").GetGuid() == adminCreatedId);
    }

    [Fact]
    public async Task LegacyCompletedRows_ReturnCompletedFieldsAndEmptyHistory()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        var adminId = await app.GetUserIdAsync(AdminFlowApiFactory.AdminEmail);
        using var admin = await app.LoginAsAdminAsync();
        var departmentId = await app.SeedDepartmentAsync();
        var approvedId = await app.SeedCompletedTransactionAsync(
            adminId, departmentId, subject: "Legacy approved");
        var rejectedId = await app.SeedCompletedTransactionAsync(
            adminId, null, rejected: true, subject: "Legacy rejected");

        foreach (var (id, expectedStatus) in new[]
        {
            (approvedId, "Approved"),
            (rejectedId, "Rejected")
        })
        {
            using var detail = await admin.GetAsync($"/api/transactions/{id}");
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
            var json = await ReadJsonAsync(detail);
            Assert.Equal(expectedStatus, json.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, json.GetProperty("currentStep").ValueKind);
            Assert.Equal(JsonValueKind.Null, json.GetProperty("assignedRole").ValueKind);
            Assert.Equal(JsonValueKind.Null, json.GetProperty("assignedDepartmentId").ValueKind);
            Assert.Equal(0, json.GetProperty("reviewHistory").GetArrayLength());
        }

        var inbox = await ReadInboxAsync(admin);
        Assert.DoesNotContain(inbox, row => row.GetProperty("id").GetGuid() == approvedId);
        Assert.DoesNotContain(inbox, row => row.GetProperty("id").GetGuid() == rejectedId);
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
