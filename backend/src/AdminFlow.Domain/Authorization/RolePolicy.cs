namespace AdminFlow.Domain.Authorization;

public static class RolePolicy
{
    private static readonly Dictionary<string, (string[] Permissions, AccessScope Scope)> Matrix = new()
    {
        [Roles.SystemAdmin] = (
            [Permissions.TransactionsRead, Permissions.TransactionsCreate, Permissions.TransactionsApprove,
             Permissions.UsersManage, Permissions.DepartmentsManage, Permissions.AuditLogsRead],
            AccessScope.All),
        [Roles.DepartmentManager] = (
            [Permissions.TransactionsRead, Permissions.TransactionsCreate, Permissions.TransactionsApprove],
            AccessScope.Department),
        [Roles.Employee] = (
            [Permissions.TransactionsRead, Permissions.TransactionsCreate],
            AccessScope.Own),
        [Roles.Auditor] = (
            [Permissions.TransactionsRead, Permissions.AuditLogsRead],
            AccessScope.All)
    };

    public static IReadOnlyCollection<string> GetPermissions(string role) =>
        Matrix.TryGetValue(role, out var entry) ? entry.Permissions : [];

    public static AccessScope? GetScope(string role) =>
        Matrix.TryGetValue(role, out var entry) ? entry.Scope : null;

    public static bool HasPermission(IEnumerable<string> roles, string permission) =>
        roles.Any(r => GetPermissions(r).Contains(permission));

    public static AccessScope? GetEffectiveScope(IEnumerable<string> roles, string permission)
    {
        AccessScope? best = null;
        foreach (var role in roles)
        {
            if (!GetPermissions(role).Contains(permission)) continue;
            var scope = GetScope(role)!.Value;
            if (best is null || scope > best) best = scope;
        }
        return best;
    }
}
