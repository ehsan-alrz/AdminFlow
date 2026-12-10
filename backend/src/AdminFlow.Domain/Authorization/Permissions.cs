namespace AdminFlow.Domain.Authorization;

public static class Permissions
{
    public const string TransactionsRead = "transactions.read";
    public const string TransactionsCreate = "transactions.create";
    public const string TransactionsApprove = "transactions.approve";
    public const string UsersManage = "users.manage";
    public const string DepartmentsManage = "departments.manage";
    public const string AuditLogsRead = "auditlogs.read";
}
