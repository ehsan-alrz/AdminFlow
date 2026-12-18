using AdminFlow.Application.Auditing;
using AdminFlow.Application.Departments;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Departments;

namespace AdminFlow.UnitTests.Application;

public class DepartmentServiceTests
{
    private readonly FakeDepartmentRepository _repository = new();
    private readonly FakeAuditWriter _audit = new();
    private readonly AuditActor _actor = new(Guid.NewGuid(), "admin@example.com");
    private readonly DepartmentService _service;

    public DepartmentServiceTests()
    {
        _service = new DepartmentService(_repository, _audit);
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
        var result = await _service.CreateAsync(
            new CreateDepartmentRequest("Operations", "ops"), _actor);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value);
        Assert.Equal("Operations", result.Value!.Name);
        Assert.Equal("OPS", result.Value.Code);
        Assert.True(result.Value.IsActive);
        Assert.Single(_repository.Items);
        Assert.Equal(1, _repository.SaveCount);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(_actor, audit.Actor);
        Assert.Equal(AuditActions.DepartmentCreated, audit.Action);
        Assert.Equal(AuditEntityTypes.Department, audit.EntityType);
        Assert.Equal(result.Value.Id, audit.EntityId);
        Assert.Equal("Created department 'Operations' (OPS).", audit.Summary);
    }

    [Fact]
    public async Task Create_WithDuplicateCode_ReturnsConflictWithoutAudit()
    {
        _repository.Seed(Department.Create("Finance", "FIN"));

        var result = await _service.CreateAsync(
            new CreateDepartmentRequest("Finance 2", "fin"), _actor);

        Assert.Equal(DepartmentError.DuplicateCode, result.Error);
        Assert.Single(_repository.Items);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Theory]
    [InlineData("", "HR")]
    [InlineData("Human Resources", "  ")]
    public async Task Create_WithMissingFields_ReturnsValidationWithoutAudit(
        string name, string code)
    {
        var result = await _service.CreateAsync(
            new CreateDepartmentRequest(name, code), _actor);

        Assert.Equal(DepartmentError.Validation, result.Error);
        Assert.NotEmpty(result.Messages);
        Assert.Empty(_repository.Items);
        Assert.Empty(_audit.Entries);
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
            department.Id, new UpdateDepartmentRequest("Financial Affairs", "fia"), _actor);

        Assert.True(result.Succeeded);
        Assert.Equal("Financial Affairs", result.Value!.Name);
        Assert.Equal("FIA", result.Value.Code);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(_actor, audit.Actor);
        Assert.Equal(AuditActions.DepartmentUpdated, audit.Action);
        Assert.Equal(AuditEntityTypes.Department, audit.EntityType);
        Assert.Equal(department.Id, audit.EntityId);
        Assert.Equal("Updated department 'Financial Affairs' (FIA).", audit.Summary);
    }

    [Fact]
    public async Task Update_WithDuplicateCode_ReturnsConflictAndKeepsData()
    {
        var finance = Department.Create("Finance", "FIN");
        var operations = Department.Create("Operations", "OPS");
        _repository.Seed(finance);
        _repository.Seed(operations);

        var result = await _service.UpdateAsync(
            operations.Id, new UpdateDepartmentRequest("Operations", "fin"), _actor);

        Assert.Equal(DepartmentError.DuplicateCode, result.Error);
        Assert.Equal("OPS", operations.Code);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Update_WhenMissing_ReturnsNotFoundWithoutAudit()
    {
        var result = await _service.UpdateAsync(
            Guid.NewGuid(), new UpdateDepartmentRequest("Finance", "FIN"), _actor);

        Assert.Equal(DepartmentError.NotFound, result.Error);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Update_KeepingOwnCode_IsAllowed()
    {
        var department = Department.Create("Finance", "FIN");
        _repository.Seed(department);

        var result = await _service.UpdateAsync(
            department.Id, new UpdateDepartmentRequest("Finance & Accounting", "fin"), _actor);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task SetActive_False_DeactivatesDepartment()
    {
        var department = Department.Create("Finance", "FIN");
        _repository.Seed(department);

        var result = await _service.SetActiveAsync(department.Id, false, _actor);

        Assert.True(result.Succeeded);
        Assert.False(result.Value!.IsActive);
        Assert.False(department.IsActive);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(_actor, audit.Actor);
        Assert.Equal(AuditActions.DepartmentDeactivated, audit.Action);
        Assert.Equal(AuditEntityTypes.Department, audit.EntityType);
        Assert.Equal(department.Id, audit.EntityId);
        Assert.Equal("Deactivated department 'Finance' (FIN).", audit.Summary);
    }

    [Fact]
    public async Task SetActive_True_ActivatesDepartment()
    {
        var department = Department.Create("Finance", "FIN");
        department.Deactivate();
        _repository.Seed(department);

        var result = await _service.SetActiveAsync(department.Id, true, _actor);

        Assert.True(result.Succeeded);
        Assert.True(result.Value!.IsActive);
        Assert.True(department.IsActive);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(_actor, audit.Actor);
        Assert.Equal(AuditActions.DepartmentActivated, audit.Action);
        Assert.Equal(AuditEntityTypes.Department, audit.EntityType);
        Assert.Equal(department.Id, audit.EntityId);
        Assert.Equal("Activated department 'Finance' (FIN).", audit.Summary);
    }

    [Fact]
    public async Task SetActive_WhenMissing_ReturnsNotFoundWithoutAudit()
    {
        var result = await _service.SetActiveAsync(Guid.NewGuid(), true, _actor);

        Assert.Equal(DepartmentError.NotFound, result.Error);
        Assert.Empty(_audit.Entries);
    }

    private sealed class FakeAuditWriter : IAuditWriter
    {
        public List<AuditCall> Entries { get; } = [];

        public Task RecordAsync(
            AuditActor actor,
            string action,
            string entityType,
            Guid entityId,
            string summary,
            CancellationToken ct = default)
        {
            Entries.Add(new AuditCall(actor, action, entityType, entityId, summary));
            return Task.CompletedTask;
        }
    }

    private sealed record AuditCall(
        AuditActor Actor, string Action, string EntityType, Guid EntityId, string Summary);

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
