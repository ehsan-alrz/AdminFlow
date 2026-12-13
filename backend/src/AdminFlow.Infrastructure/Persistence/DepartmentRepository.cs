using AdminFlow.Application.Departments;
using AdminFlow.Domain.Departments;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Persistence;

public sealed class DepartmentRepository(AppDbContext context) : IDepartmentRepository
{
    public async Task<IReadOnlyList<Department>> GetAllAsync(CancellationToken ct = default) =>
        await context.Departments
            .AsNoTracking()
            .OrderBy(department => department.Name)
            .ToListAsync(ct);

    public Task<Department?> FindAsync(Guid id, CancellationToken ct = default) =>
        context.Departments.SingleOrDefaultAsync(department => department.Id == id, ct);

    public Task<bool> CodeExistsAsync(string code, Guid? excludeId = null, CancellationToken ct = default)
    {
        var normalized = code.Trim().ToUpperInvariant();

        return context.Departments.AnyAsync(
            department => department.Code == normalized &&
                          (excludeId == null || department.Id != excludeId),
            ct);
    }

    public void Add(Department department) => context.Departments.Add(department);

    public Task SaveChangesAsync(CancellationToken ct = default) => context.SaveChangesAsync(ct);
}
