using AdminFlow.Application.Auditing;

namespace AdminFlow.Application.Departments;

public interface IDepartmentService
{
    Task<IReadOnlyList<DepartmentDto>> GetAllAsync(CancellationToken ct = default);

    Task<DepartmentResult<DepartmentDto>> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<DepartmentResult<DepartmentDto>> CreateAsync(
        CreateDepartmentRequest request, AuditActor actor, CancellationToken ct = default);

    Task<DepartmentResult<DepartmentDto>> UpdateAsync(
        Guid id, UpdateDepartmentRequest request, AuditActor actor, CancellationToken ct = default);

    Task<DepartmentResult<DepartmentDto>> SetActiveAsync(
        Guid id, bool isActive, AuditActor actor, CancellationToken ct = default);
}
