using AdminFlow.Application.Departments;
using AdminFlow.Application.Users;
using AdminFlow.Domain.Authorization;
using AdminFlow.Domain.Departments;

namespace AdminFlow.UnitTests.Application;

public class UserServiceTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakeDepartmentRepository _departments = new();
    private readonly UserService _service;

    public UserServiceTests()
    {
        _service = new UserService(_users, _departments);
    }

    [Fact]
    public async Task List_ReturnsTheRepositoryUsers()
    {
        _users.Seed(new UserSummaryDto(
            Guid.NewGuid(), "ada@example.com", "Ada Lovelace",
            Roles.Employee, null, null));

        var result = await _service.ListAsync();

        Assert.Single(result);
        Assert.Equal("ada@example.com", result[0].Email);
        Assert.Equal(Roles.Employee, result[0].Role);
    }

    [Fact]
    public async Task Create_EmployeeWithActiveDepartment_ReturnsDtoAndPersists()
    {
        var department = _departments.Seed("Finance", "FIN");

        var result = await _service.CreateAsync(new CreateUserRequest(
            "  ada@example.com ", " Ada Lovelace ", "Passw0rd!", Roles.Employee, department.Id));

        Assert.True(result.Succeeded);
        Assert.Equal("ada@example.com", result.Value!.Email);
        Assert.Equal("Ada Lovelace", result.Value.FullName);
        Assert.Equal(Roles.Employee, result.Value.Role);
        Assert.Equal(department.Id, result.Value.DepartmentId);
        Assert.Equal("Finance", result.Value.DepartmentName);

        var created = Assert.Single(_users.Created);
        Assert.Equal("ada@example.com", created.Email);
        Assert.Equal("Ada Lovelace", created.FullName);
        Assert.Equal("Passw0rd!", created.Password);
        Assert.Equal(Roles.Employee, created.Role);
        Assert.Equal(department.Id, created.DepartmentId);
    }

    [Fact]
    public async Task Create_DepartmentManagerWithActiveDepartment_Succeeds()
    {
        var department = _departments.Seed("Finance", "FIN");

        var result = await _service.CreateAsync(new CreateUserRequest(
            "manager@example.com", "Grace Hopper", "Passw0rd!",
            Roles.DepartmentManager, department.Id));

        Assert.True(result.Succeeded);
        Assert.Equal(Roles.DepartmentManager, result.Value!.Role);
    }

    [Fact]
    public async Task Create_SystemAdminWithoutDepartment_Succeeds()
    {
        var result = await _service.CreateAsync(new CreateUserRequest(
            "root@example.com", "Root", "Passw0rd!", Roles.SystemAdmin, null));

        Assert.True(result.Succeeded);
        Assert.Null(result.Value!.DepartmentId);
        Assert.Null(result.Value.DepartmentName);
        Assert.Single(_users.Created);
    }

    [Fact]
    public async Task Create_WithUnknownRole_ReturnsValidationWithoutCreating()
    {
        var result = await _service.CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", "Wizard", null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithDuplicateEmail_ReturnsConflictWithoutCreating()
    {
        _users.Seed(new UserSummaryDto(
            Guid.NewGuid(), "ada@example.com", "Ada Lovelace", Roles.Auditor, null, null));

        var result = await _service.CreateAsync(new CreateUserRequest(
            "ADA@example.com", "Ada Again", "Passw0rd!", Roles.Auditor, null));

        Assert.Equal(UserError.Conflict, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_EmployeeWithoutDepartment_ReturnsValidation()
    {
        var result = await _service.CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Employee, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithInactiveDepartment_ReturnsValidation()
    {
        var department = _departments.Seed("Finance", "FIN");
        department.Deactivate();

        var result = await _service.CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Employee, department.Id));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithUnknownDepartment_ReturnsValidation()
    {
        var result = await _service.CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Employee, Guid.NewGuid()));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithOverlongFullName_ReturnsValidationWithoutCreating()
    {
        var result = await _service.CreateAsync(new CreateUserRequest(
            "ada@example.com", new string('a', 201), "Passw0rd!", Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithOverlongEmail_ReturnsValidationWithoutCreating()
    {
        var email = $"{new string('a', 250)}@example.com";

        var result = await _service.CreateAsync(new CreateUserRequest(
            email, "Ada Lovelace", "Passw0rd!", Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WhenRepositoryReportsDuplicate_ReturnsConflict()
    {
        _users.CreateAsConflict = true;

        var result = await _service.CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Auditor, null));

        Assert.Equal(UserError.Conflict, result.Error);
    }

    [Fact]
    public async Task Create_WhenIdentityRejectsThePassword_ReturnsValidation()
    {
        _users.FailCreate = true;
        _users.CreateErrors.Add("Passwords must have at least one non alphanumeric character.");

        var result = await _service.CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "password", Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Contains("non alphanumeric", result.Messages[0]);
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        private readonly List<UserSummaryDto> _items = [];

        public List<CreateCall> Created { get; } = [];
        public List<string> CreateErrors { get; } = [];
        public bool FailCreate { get; set; }
        public bool CreateAsConflict { get; set; }

        public void Seed(UserSummaryDto user) => _items.Add(user);

        public Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UserSummaryDto>>(_items.ToList());

        public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) =>
            Task.FromResult(_items.Any(user =>
                string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase)));

        public Task<UserCreateOutcome> CreateAsync(
            string email,
            string fullName,
            string password,
            string role,
            Guid? departmentId,
            CancellationToken ct = default)
        {
            Created.Add(new CreateCall(email, fullName, password, role, departmentId));

            if (CreateAsConflict)
            {
                return Task.FromResult(UserCreateOutcome.Conflict(
                    "A user with that email already exists."));
            }

            if (FailCreate)
            {
                return Task.FromResult(UserCreateOutcome.Fail(CreateErrors.ToArray()));
            }

            var id = Guid.NewGuid();
            _items.Add(new UserSummaryDto(id, email, fullName, role, departmentId, null));
            return Task.FromResult(UserCreateOutcome.Ok(id));
        }
    }

    private sealed class FakeDepartmentRepository : IDepartmentRepository
    {
        private readonly List<Department> _items = [];

        public Department Seed(string name, string code)
        {
            var department = Department.Create(name, code);
            _items.Add(department);
            return department;
        }

        public Task<IReadOnlyList<Department>> GetAllAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Department>>(_items.ToList());

        public Task<Department?> FindAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_items.SingleOrDefault(department => department.Id == id));

        public Task<bool> CodeExistsAsync(
            string code, Guid? excludeId = null, CancellationToken ct = default) =>
            Task.FromResult(false);

        public void Add(Department department) => _items.Add(department);

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    public sealed record CreateCall(
        string Email, string FullName, string Password, string Role, Guid? DepartmentId);
}
