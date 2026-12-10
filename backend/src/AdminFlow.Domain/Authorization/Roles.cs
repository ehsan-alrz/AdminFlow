namespace AdminFlow.Domain.Authorization;

public static class Roles
{
    public const string SystemAdmin = "SystemAdmin";
    public const string DepartmentManager = "DepartmentManager";
    public const string Employee = "Employee";
    public const string Auditor = "Auditor";

    public static readonly IReadOnlyList<string> All =
    [
        SystemAdmin, DepartmentManager, Employee, Auditor
    ];
}
