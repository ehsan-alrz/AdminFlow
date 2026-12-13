using AdminFlow.Domain.Departments;

namespace AdminFlow.Application.Departments;

public sealed class DepartmentService(IDepartmentRepository repository) : IDepartmentService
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
        CreateDepartmentRequest request, CancellationToken ct = default)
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

        return DepartmentResult<DepartmentDto>.Ok(Map(department));
    }

    public async Task<DepartmentResult<DepartmentDto>> UpdateAsync(
        Guid id, UpdateDepartmentRequest request, CancellationToken ct = default)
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

        return DepartmentResult<DepartmentDto>.Ok(Map(department));
    }

    public async Task<DepartmentResult<DepartmentDto>> SetActiveAsync(
        Guid id, bool isActive, CancellationToken ct = default)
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

        return DepartmentResult<DepartmentDto>.Ok(Map(department));
    }

    private static DepartmentResult<DepartmentDto> DuplicateCode(string code) =>
        DepartmentResult<DepartmentDto>.Fail(
            DepartmentError.DuplicateCode,
            $"A department with code '{code.ToUpperInvariant()}' already exists.");

    private static DepartmentDto Map(Department department) =>
        new(department.Id, department.Name, department.Code, department.IsActive);
}
