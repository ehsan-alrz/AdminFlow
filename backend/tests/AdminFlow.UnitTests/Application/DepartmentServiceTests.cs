using AdminFlow.Application.Departments;
using AdminFlow.Domain.Departments;

namespace AdminFlow.UnitTests.Application;

public class DepartmentServiceTests
{
    private readonly FakeDepartmentRepository _repository = new();
    private readonly DepartmentService _service;

    public DepartmentServiceTests()
    {
        _service = new DepartmentService(_repository);
    }

    [Fact]
    public async Task GetAll_ReturnsDepartmentsOrderedByName()
    {
        _repository.Seed(Department.Create("Finance", "FIN"));
        _repository.Seed(Department.Create("Human Resources", "HR"));

        var result = await _service.GetAllAsync();

        Assert.Equal(["Finance", "Human Resources"], result.Select(d => d.Name));
    }

    [Fact]
    public async Task Create_WithValidData_ReturnsDtoAndPersists()
    {
        var result = await _service.CreateAsync(new CreateDepartmentRequest("Operations", "ops"));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value);
        Assert.Equal("Operations", result.Value!.Name);
        Assert.Equal("OPS", result.Value.Code);
        Assert.True(result.Value.IsActive);
        Assert.Single(_repository.Items);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task Create_WithDuplicateCode_ReturnsConflict()
    {
        _repository.Seed(Department.Create("Finance", "FIN"));

        var result = await _service.CreateAsync(new CreateDepartmentRequest("Finance 2", "fin"));

        Assert.Equal(DepartmentError.DuplicateCode, result.Error);
        Assert.Single(_repository.Items);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Theory]
    [InlineData("", "HR")]
    [InlineData("Human Resources", "  ")]
    public async Task Create_WithMissingFields_ReturnsValidation(string name, string code)
    {
        var result = await _service.CreateAsync(new CreateDepartmentRequest(name, code));

        Assert.Equal(DepartmentError.Validation, result.Error);
        Assert.NotEmpty(result.Messages);
        Assert.Empty(_repository.Items);
    }

    [Fact]
    public async Task GetById_WhenMissing_ReturnsNotFound()
    {
        var result = await _service.GetByIdAsync(Guid.NewGuid());

        Assert.Equal(DepartmentError.NotFound, result.Error);
    }

    [Fact]
    public async Task Update_WithValidData_ChangesNameAndCode()
    {
        var department = Department.Create("Finance", "FIN");
        _repository.Seed(department);

        var result = await _service.UpdateAsync(
            department.Id, new UpdateDepartmentRequest("Financial Affairs", "fia"));

        Assert.True(result.Succeeded);
        Assert.Equal("Financial Affairs", result.Value!.Name);
        Assert.Equal("FIA", result.Value.Code);
    }

    [Fact]
    public async Task Update_WithDuplicateCode_ReturnsConflictAndKeepsData()
    {
        var finance = Department.Create("Finance", "FIN");
        var operations = Department.Create("Operations", "OPS");
        _repository.Seed(finance);
        _repository.Seed(operations);

        var result = await _service.UpdateAsync(
            operations.Id, new UpdateDepartmentRequest("Operations", "fin"));

        Assert.Equal(DepartmentError.DuplicateCode, result.Error);
        Assert.Equal("OPS", operations.Code);
    }

    [Fact]
    public async Task Update_KeepingOwnCode_IsAllowed()
    {
        var department = Department.Create("Finance", "FIN");
        _repository.Seed(department);

        var result = await _service.UpdateAsync(
            department.Id, new UpdateDepartmentRequest("Finance & Accounting", "fin"));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task SetActive_False_DeactivatesDepartment()
    {
        var department = Department.Create("Finance", "FIN");
        _repository.Seed(department);

        var result = await _service.SetActiveAsync(department.Id, false);

        Assert.True(result.Succeeded);
        Assert.False(result.Value!.IsActive);
        Assert.False(department.IsActive);
    }

    [Fact]
    public async Task SetActive_WhenMissing_ReturnsNotFound()
    {
        var result = await _service.SetActiveAsync(Guid.NewGuid(), true);

        Assert.Equal(DepartmentError.NotFound, result.Error);
    }

    private sealed class FakeDepartmentRepository : IDepartmentRepository
    {
        private readonly List<Department> _items = [];

        public IReadOnlyList<Department> Items => _items;
        public int SaveCount { get; private set; }

        public void Seed(Department department) => _items.Add(department);

        public Task<IReadOnlyList<Department>> GetAllAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Department>>(
                _items.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList());

        public Task<Department?> FindAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_items.SingleOrDefault(d => d.Id == id));

        public Task<bool> CodeExistsAsync(string code, Guid? excludeId = null, CancellationToken ct = default) =>
            Task.FromResult(_items.Any(d =>
                d.Id != excludeId &&
                string.Equals(d.Code, code.Trim().ToUpperInvariant(), StringComparison.OrdinalIgnoreCase)));

        public void Add(Department department) => _items.Add(department);

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
