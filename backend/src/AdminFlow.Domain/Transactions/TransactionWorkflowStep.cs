namespace AdminFlow.Domain.Transactions;

/// <summary>
/// Fixed, server-owned approval steps. A submitted transaction is assigned to
/// exactly one of these steps until a reviewer completes or rejects it.
/// </summary>
public enum TransactionWorkflowStep
{
    DepartmentManagerReview,
    SystemAdminApproval
}
