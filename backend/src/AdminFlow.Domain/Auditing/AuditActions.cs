namespace AdminFlow.Domain.Auditing;

public static class AuditActions
{
    public const string UserCreated = "user.created";
    public const string UserUpdated = "user.updated";
    public const string UserActivated = "user.activated";
    public const string UserDeactivated = "user.deactivated";

    public const string DepartmentCreated = "department.created";
    public const string DepartmentUpdated = "department.updated";
    public const string DepartmentActivated = "department.activated";
    public const string DepartmentDeactivated = "department.deactivated";

    public const string TransactionCreated = "transaction.created";
    public const string TransactionStepApproved = "transaction.step-approved";
    public const string TransactionApproved = "transaction.approved";
    public const string TransactionRejected = "transaction.rejected";
}
