using System.Security.Claims;
using AdminFlow.API.Authorization;
using AdminFlow.Domain.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace AdminFlow.UnitTests.Authorization;

public class PermissionAuthorizationHandlerTests
{
    private readonly PermissionAuthorizationHandler _handler = new();

    [Fact]
    public async Task Succeeds_WhenRoleGrantsThePermission()
    {
        var context = ContextFor([Roles.SystemAdmin], Permissions.DepartmentsManage);

        await _handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task DoesNotSucceed_WhenRoleLacksThePermission()
    {
        var context = ContextFor([Roles.Employee], Permissions.DepartmentsManage);

        await _handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task DoesNotSucceed_WhenAnotherPermissionIsGranted()
    {
        var context = ContextFor([Roles.DepartmentManager], Permissions.UsersManage);

        await _handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task Succeeds_WhenAnyOfMultipleRolesGrantsThePermission()
    {
        var context = ContextFor(
            [Roles.Employee, Roles.Auditor], Permissions.AuditLogsRead);

        await _handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task DoesNotSucceed_ForAnonymousUser()
    {
        var context = new AuthorizationHandlerContext(
            [new PermissionRequirement(Permissions.DepartmentsManage)],
            new ClaimsPrincipal(new ClaimsIdentity()),
            resource: null);

        await _handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    private static AuthorizationHandlerContext ContextFor(string[] roles, string permission)
    {
        var identity = new ClaimsIdentity(
            roles.Select(role => new Claim(ClaimTypes.Role, role)), authenticationType: "test");

        return new AuthorizationHandlerContext(
            [new PermissionRequirement(permission)],
            new ClaimsPrincipal(identity),
            resource: null);
    }
}
