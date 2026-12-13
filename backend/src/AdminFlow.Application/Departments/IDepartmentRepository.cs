using AdminFlow.Domain.Departments;

namespace AdminFlow.Application.Departments;

public interface IDepartmentRepository
{
    Task<IReadOnlyList<Department>> GetAllAsync(CancellationToken ct = default);

    Task<Department?> FindAsync(Guid id, CancellationToken ct = default);

    Task<bool> CodeExistsAsync(string code, Guid? excludeId = null, CancellationToken ct = default);

    void Add(Department department);

    Task SaveChangesAsync(CancellationToken ct = default);
}
