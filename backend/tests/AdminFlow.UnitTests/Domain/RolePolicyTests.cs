using AdminFlow.Domain.Authorization;

namespace AdminFlow.UnitTests.Domain;

public class RolePolicyTests
{
    [Fact]
    public void Employee_CanCreate_ButCannotApprove()
    {
        var roles = new[] { Roles.Employee };

        Assert.True(RolePolicy.HasPermission(roles, Permissions.TransactionsCreate));
        Assert.False(RolePolicy.HasPermission(roles, Permissions.TransactionsApprove));
    }

    [Fact]
    public void Auditor_CanRead_ButCannotCreate()
    {
        var roles = new[] { Roles.Auditor };

        Assert.True(RolePolicy.HasPermission(roles, Permissions.TransactionsRead));
        Assert.False(RolePolicy.HasPermission(roles, Permissions.TransactionsCreate));
    }

    [Theory]
    [InlineData(Roles.SystemAdmin, AccessScope.All)]
    [InlineData(Roles.DepartmentManager, AccessScope.Department)]
    [InlineData(Roles.Employee, AccessScope.Own)]
    [InlineData(Roles.Auditor, AccessScope.All)]
    public void EffectiveScope_ForSingleRole_MatchesMatrix(string role, AccessScope expected)
    {
        var scope = RolePolicy.GetEffectiveScope([role], Permissions.TransactionsRead);

        Assert.Equal(expected, scope);
    }

    [Fact]
    public void EffectiveScope_WithMultipleRoles_ReturnsWidest()
    {
        var scope = RolePolicy.GetEffectiveScope(
            [Roles.Employee, Roles.DepartmentManager], Permissions.TransactionsRead);

        Assert.Equal(AccessScope.Department, scope);
    }

    [Fact]
    public void EffectiveScope_WithSystemAdminAndDepartmentManager_ForApprove_ReturnsAll()
    {
        var scope = RolePolicy.GetEffectiveScope(
            [Roles.DepartmentManager, Roles.SystemAdmin], Permissions.TransactionsApprove);

        Assert.Equal(AccessScope.All, scope);
    }

    [Fact]
    public void EffectiveScope_WithoutPermission_ReturnsNull()
    {
        var scope = RolePolicy.GetEffectiveScope([Roles.Employee], Permissions.UsersManage);

        Assert.Null(scope);
    }

    [Fact]
    public void UnknownRole_HasNoPermissions()
    {
        Assert.False(RolePolicy.HasPermission(["Ghost"], Permissions.TransactionsRead));
    }
}
