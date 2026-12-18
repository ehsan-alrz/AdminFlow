using AdminFlow.Application.Auditing;
using AdminFlow.Application.Departments;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Departments;

namespace AdminFlow.Application.Departments;

public sealed class DepartmentService(
    IDepartmentRepository repository,
    IAuditWriter audit) : IDepartmentService
{
    public async Task<IReadOnlyList<DepartmentDto>> GetAllAsync(CancellationToken ct = default)
    {
        var departments = await repository.GetAllAsync(ct);
        return departments.Select(Map).ToList();
    }

    public async Task<DepartmentResult<DepartmentDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var department = await repository.FindAsync(id, ct);
        return department is null
            ? DepartmentResult<DepartmentDto>.Fail(DepartmentError.NotFound, "Department not found.")
            : DepartmentResult<DepartmentDto>.Ok(Map(department));
    }

    public async Task<DepartmentResult<DepartmentDto>> CreateAsync(
        CreateDepartmentRequest request, AuditActor actor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Code))
        {
            return DepartmentResult<DepartmentDto>.Fail(
                DepartmentError.Validation, "Department name and code are required.");
        }

        var code = request.Code.Trim();
        if (await repository.CodeExistsAsync(code, null, ct))
        {
            return DuplicateCode(code);
        }

        Department department;
        try
        {
            department = Department.Create(request.Name, code);
        }
        catch (ArgumentException ex)
        {
            return DepartmentResult<DepartmentDto>.Fail(DepartmentError.Validation, ex.Message);
        }

        repository.Add(department);
        await repository.SaveChangesAsync(ct);
        await audit.RecordAsync(
            actor,
            AuditActions.DepartmentCreated,
            AuditEntityTypes.Department,
            department.Id,
            $"Created department '{department.Name}' ({department.Code}).",
            ct);

        return DepartmentResult<DepartmentDto>.Ok(Map(department));
    }

    public async Task<DepartmentResult<DepartmentDto>> UpdateAsync(
        Guid id, UpdateDepartmentRequest request, AuditActor actor, CancellationToken ct = default)
    {
        var department = await repository.FindAsync(id, ct);
        if (department is null)
        {
            return DepartmentResult<DepartmentDto>.Fail(DepartmentError.NotFound, "Department not found.");
        }

        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Code))
        {
            return DepartmentResult<DepartmentDto>.Fail(
                DepartmentError.Validation, "Department name and code are required.");
        }

        var code = request.Code.Trim();
        if (await repository.CodeExistsAsync(code, id, ct))
        {
            return DuplicateCode(code);
        }

        try
        {
            department.Update(request.Name, code);
        }
        catch (ArgumentException ex)
        {
            return DepartmentResult<DepartmentDto>.Fail(DepartmentError.Validation, ex.Message);
        }

        await repository.SaveChangesAsync(ct);
        await audit.RecordAsync(
            actor,
            AuditActions.DepartmentUpdated,
            AuditEntityTypes.Department,
            department.Id,
            $"Updated department '{department.Name}' ({department.Code}).",
            ct);

        return DepartmentResult<DepartmentDto>.Ok(Map(department));
    }

    public async Task<DepartmentResult<DepartmentDto>> SetActiveAsync(
        Guid id, bool isActive, AuditActor actor, CancellationToken ct = default)
    {
        var department = await repository.FindAsync(id, ct);
        if (department is null)
        {
            return DepartmentResult<DepartmentDto>.Fail(DepartmentError.NotFound, "Department not found.");
        }

        if (isActive)
        {
            department.Activate();
        }
        else
        {
            department.Deactivate();
        }

        await repository.SaveChangesAsync(ct);
        await audit.RecordAsync(
            actor,
            isActive ? AuditActions.DepartmentActivated : AuditActions.DepartmentDeactivated,
            AuditEntityTypes.Department,
            department.Id,
            $"{(isActive ? "Activated" : "Deactivated")} department '{department.Name}' ({department.Code}).",
            ct);

        return DepartmentResult<DepartmentDto>.Ok(Map(department));
    }

    private static DepartmentResult<DepartmentDto> DuplicateCode(string code) =>
        DepartmentResult<DepartmentDto>.Fail(
            DepartmentError.DuplicateCode,
            $"A department with code '{code.ToUpperInvariant()}' already exists.");

    private static DepartmentDto Map(Department department) =>
        new(department.Id, department.Name, department.Code, department.IsActive);
}
