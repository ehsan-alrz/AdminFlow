using AdminFlow.Application.Auditing;
using AdminFlow.Application.Departments;
using AdminFlow.Application.Users;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Authorization;
using AdminFlow.Domain.Departments;

namespace AdminFlow.UnitTests.Application;

public class UserServiceTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakeDepartmentRepository _departments = new();
    private readonly FakeAuditWriter _audit = new();
    private readonly AuditActor _actor = new(Guid.NewGuid(), "admin@example.com");
    private readonly UserService _service;

    public UserServiceTests()
    {
        _service = new UserService(_users, _departments, _audit);
    }

    private Task<UserResult<UserSummaryDto>> CreateAsync(CreateUserRequest request) =>
        _service.CreateAsync(request, _actor);

    private Task<UserResult<UserSummaryDto>> UpdateAsync(Guid id, UpdateUserRequest request) =>
        _service.UpdateAsync(id, request, _actor);

    private Task<UserResult<UserSummaryDto>> SetActiveAsync(
        Guid id, bool isActive, AuditActor? actor = null) =>
        _service.SetActiveAsync(id, isActive, actor ?? _actor);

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

        var result = await CreateAsync(new CreateUserRequest(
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

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(_actor, audit.Actor);
        Assert.Equal(AuditActions.UserCreated, audit.Action);
        Assert.Equal(AuditEntityTypes.User, audit.EntityType);
        Assert.Equal(result.Value.Id, audit.EntityId);
        Assert.Equal("Created user 'ada@example.com' with role Employee.", audit.Summary);
        Assert.DoesNotContain("Passw0rd!", audit.Summary);
    }

    [Fact]
    public async Task Create_DepartmentManagerWithActiveDepartment_Succeeds()
    {
        var department = _departments.Seed("Finance", "FIN");

        var result = await CreateAsync(new CreateUserRequest(
            "manager@example.com", "Grace Hopper", "Passw0rd!",
            Roles.DepartmentManager, department.Id));

        Assert.True(result.Succeeded);
        Assert.Equal(Roles.DepartmentManager, result.Value!.Role);
    }

    [Fact]
    public async Task Create_SystemAdminWithoutDepartment_Succeeds()
    {
        var result = await CreateAsync(new CreateUserRequest(
            "root@example.com", "Root", "Passw0rd!", Roles.SystemAdmin, null));

        Assert.True(result.Succeeded);
        Assert.Null(result.Value!.DepartmentId);
        Assert.Null(result.Value.DepartmentName);
        Assert.Single(_users.Created);
    }

    [Fact]
    public async Task Create_WithUnknownRole_ReturnsValidationWithoutCreating()
    {
        var result = await CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", "Wizard", null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithDuplicateEmail_ReturnsConflictWithoutCreating()
    {
        _users.Seed(new UserSummaryDto(
            Guid.NewGuid(), "ada@example.com", "Ada Lovelace", Roles.Auditor, null, null));

        var result = await CreateAsync(new CreateUserRequest(
            "ADA@example.com", "Ada Again", "Passw0rd!", Roles.Auditor, null));

        Assert.Equal(UserError.Conflict, result.Error);
        Assert.Empty(_users.Created);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Create_EmployeeWithoutDepartment_ReturnsValidation()
    {
        var result = await CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Employee, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Create_WithInactiveDepartment_ReturnsValidation()
    {
        var department = _departments.Seed("Finance", "FIN");
        department.Deactivate();

        var result = await CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Employee, department.Id));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithUnknownDepartment_ReturnsValidation()
    {
        var result = await CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Employee, Guid.NewGuid()));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithOverlongFullName_ReturnsValidationWithoutCreating()
    {
        var result = await CreateAsync(new CreateUserRequest(
            "ada@example.com", new string('a', 201), "Passw0rd!", Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WithOverlongEmail_ReturnsValidationWithoutCreating()
    {
        var email = $"{new string('a', 250)}@example.com";

        var result = await CreateAsync(new CreateUserRequest(
            email, "Ada Lovelace", "Passw0rd!", Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Created);
    }

    [Fact]
    public async Task Create_WhenRepositoryReportsDuplicate_ReturnsConflict()
    {
        _users.CreateAsConflict = true;

        var result = await CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Auditor, null));

        Assert.Equal(UserError.Conflict, result.Error);
    }

    [Fact]
    public async Task Create_WhenIdentityRejectsThePassword_ReturnsValidation()
    {
        _users.FailCreate = true;
        _users.CreateErrors.Add("Passwords must have at least one non alphanumeric character.");

        var result = await CreateAsync(new CreateUserRequest(
            "ada@example.com", "Ada Lovelace", "password", Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Contains("non alphanumeric", result.Messages[0]);
    }

    [Fact]
    public async Task Update_ChangesFullNameRoleAndDepartment()
    {
        var oldDepartment = _departments.Seed("Support", "SUP");
        var newDepartment = _departments.Seed("Finance", "FIN");
        var user = new UserSummaryDto(
            Guid.NewGuid(), "ada@example.com", "Ada Lovelace",
            Roles.Employee, oldDepartment.Id, oldDepartment.Name, true);
        _users.Seed(user);

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            "  Grace Hopper ", Roles.DepartmentManager, newDepartment.Id));

        Assert.True(result.Succeeded);
        Assert.Equal(user.Id, result.Value!.Id);
        Assert.Equal("ada@example.com", result.Value.Email);
        Assert.Equal("Grace Hopper", result.Value.FullName);
        Assert.Equal(Roles.DepartmentManager, result.Value.Role);
        Assert.Equal(newDepartment.Id, result.Value.DepartmentId);
        Assert.Equal("Finance", result.Value.DepartmentName);
        Assert.True(result.Value.IsActive);

        var update = Assert.Single(_users.Updates);
        Assert.Equal(user.Id, update.Id);
        Assert.Equal("Grace Hopper", update.FullName);
        Assert.Equal(Roles.DepartmentManager, update.Role);
        Assert.Equal(newDepartment.Id, update.DepartmentId);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(_actor, audit.Actor);
        Assert.Equal(AuditActions.UserUpdated, audit.Action);
        Assert.Equal(AuditEntityTypes.User, audit.EntityType);
        Assert.Equal(user.Id, audit.EntityId);
        Assert.Equal(
            "Updated user 'ada@example.com' to 'Grace Hopper' with role DepartmentManager in department 'Finance'.",
            audit.Summary);
    }

    [Fact]
    public async Task Update_DepartmentManagerWithoutDepartment_ReturnsValidationWithoutUpdating()
    {
        var user = SeedUser();

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            "Grace Hopper", Roles.DepartmentManager, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Updates);
    }

    [Fact]
    public async Task Update_WithUnknownRole_ReturnsValidationWithoutUpdating()
    {
        var user = SeedUser();

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            "Grace Hopper", "Wizard", null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Updates);
    }

    [Fact]
    public async Task Update_WithBlankFullName_ReturnsValidationWithoutUpdating()
    {
        var user = SeedUser();

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            "   ", Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Updates);
    }

    [Fact]
    public async Task Update_WithOverlongFullName_ReturnsValidationWithoutUpdating()
    {
        var user = SeedUser();

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            new string('a', 201), Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Updates);
    }

    [Fact]
    public async Task Update_WithUnknownDepartment_ReturnsValidationWithoutUpdating()
    {
        var user = SeedUser();

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            "Grace Hopper", Roles.Employee, Guid.NewGuid()));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Updates);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Update_WithInactiveDepartment_ReturnsValidationWithoutUpdating()
    {
        var user = SeedUser();
        var department = _departments.Seed("Finance", "FIN");
        department.Deactivate();

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            "Grace Hopper", Roles.DepartmentManager, department.Id));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Empty(_users.Updates);
    }

    [Fact]
    public async Task Update_UnknownUser_ReturnsNotFound()
    {
        var result = await UpdateAsync(Guid.NewGuid(), new UpdateUserRequest(
            "Grace Hopper", Roles.Auditor, null));

        Assert.Equal(UserError.NotFound, result.Error);
        Assert.Empty(_users.Updates);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Update_WhenRepositoryCannotFindUser_ReturnsNotFound()
    {
        var user = SeedUser();
        _users.UpdateAsMissing = true;

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            "Grace Hopper", Roles.Auditor, null));

        Assert.Equal(UserError.NotFound, result.Error);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Update_WhenRepositoryRejectsTheChange_ReturnsValidation()
    {
        var user = SeedUser();
        _users.FailUpdate = true;
        _users.UpdateErrors.Add("User update failed.");

        var result = await UpdateAsync(user.Id, new UpdateUserRequest(
            "Grace Hopper", Roles.Auditor, null));

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Contains("update failed", result.Messages[0]);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetActive_DeactivatingSelf_ReturnsConflictWithoutUpdating()
    {
        var user = SeedUser();

        var result = await SetActiveAsync(
            user.Id, isActive: false, _actor with { UserId = user.Id });

        Assert.Equal(UserError.Conflict, result.Error);
        Assert.Empty(_users.Activations);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetActive_UnknownUser_ReturnsNotFound()
    {
        var result = await SetActiveAsync(Guid.NewGuid(), isActive: false);

        Assert.Equal(UserError.NotFound, result.Error);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetActive_DeactivateAnotherUser_ReturnsInactiveSummary()
    {
        var user = SeedUser();

        var result = await SetActiveAsync(user.Id, isActive: false);

        Assert.True(result.Succeeded);
        Assert.False(result.Value!.IsActive);
        var activation = Assert.Single(_users.Activations);
        Assert.Equal(user.Id, activation.Id);
        Assert.False(activation.IsActive);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(_actor, audit.Actor);
        Assert.Equal(AuditActions.UserDeactivated, audit.Action);
        Assert.Equal(AuditEntityTypes.User, audit.EntityType);
        Assert.Equal(user.Id, audit.EntityId);
        Assert.Equal("Deactivated user 'ada@example.com'.", audit.Summary);
    }

    [Fact]
    public async Task SetActive_ActivateAnotherUser_ReturnsActiveSummary()
    {
        var user = SeedUser(isActive: false);

        var result = await SetActiveAsync(user.Id, isActive: true);

        Assert.True(result.Succeeded);
        Assert.True(result.Value!.IsActive);
        var activation = Assert.Single(_users.Activations);
        Assert.True(activation.IsActive);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(_actor, audit.Actor);
        Assert.Equal(AuditActions.UserActivated, audit.Action);
        Assert.Equal(AuditEntityTypes.User, audit.EntityType);
        Assert.Equal(user.Id, audit.EntityId);
        Assert.Equal("Activated user 'ada@example.com'.", audit.Summary);
    }

    [Fact]
    public async Task SetActive_WhenRepositoryCannotFindUser_ReturnsNotFound()
    {
        var user = SeedUser();
        _users.SetActiveAsMissing = true;

        var result = await SetActiveAsync(user.Id, isActive: false);

        Assert.Equal(UserError.NotFound, result.Error);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetActive_WhenRepositoryRejectsTheChange_ReturnsValidation()
    {
        var user = SeedUser();
        _users.FailSetActive = true;
        _users.SetActiveErrors.Add("Activation update failed.");

        var result = await SetActiveAsync(user.Id, isActive: false);

        Assert.Equal(UserError.Validation, result.Error);
        Assert.Contains("Activation update failed", result.Messages[0]);
        Assert.Empty(_audit.Entries);
    }

    private UserSummaryDto SeedUser(bool isActive = true)
    {
        var user = new UserSummaryDto(
            Guid.NewGuid(), "ada@example.com", "Ada Lovelace",
            Roles.Employee, Guid.NewGuid(), "Support", isActive);
        _users.Seed(user);
        return user;
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        private readonly List<UserSummaryDto> _items = [];

        public List<CreateCall> Created { get; } = [];
        public List<string> CreateErrors { get; } = [];
        public bool FailCreate { get; set; }
        public bool CreateAsConflict { get; set; }
        public List<UpdateCall> Updates { get; } = [];
        public bool UpdateAsMissing { get; set; }
        public bool FailUpdate { get; set; }
        public List<string> UpdateErrors { get; } = [];
        public List<ActivationCall> Activations { get; } = [];
        public bool SetActiveAsMissing { get; set; }
        public bool FailSetActive { get; set; }
        public List<string> SetActiveErrors { get; } = [];

        public void Seed(UserSummaryDto user) => _items.Add(user);

        public Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UserSummaryDto>>(_items.ToList());

        public Task<UserSummaryDto?> FindAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_items.SingleOrDefault(user => user.Id == id));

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

        public Task<UserUpdateOutcome> UpdateAsync(
            Guid id,
            string fullName,
            string role,
            Guid? departmentId,
            CancellationToken ct = default)
        {
            Updates.Add(new UpdateCall(id, fullName, role, departmentId));

            if (UpdateAsMissing)
            {
                return Task.FromResult(UserUpdateOutcome.Missing());
            }

            if (FailUpdate)
            {
                return Task.FromResult(UserUpdateOutcome.Fail(UpdateErrors.ToArray()));
            }

            var index = _items.FindIndex(user => user.Id == id);

            if (index < 0)
            {
                return Task.FromResult(UserUpdateOutcome.Missing());
            }

            _items[index] = _items[index] with
            {
                FullName = fullName,
                Role = role,
                DepartmentId = departmentId
            };

            return Task.FromResult(UserUpdateOutcome.Ok());
        }

        public Task<UserUpdateOutcome> SetActiveAsync(
            Guid id, bool isActive, CancellationToken ct = default)
        {
            Activations.Add(new ActivationCall(id, isActive));

            if (SetActiveAsMissing)
            {
                return Task.FromResult(UserUpdateOutcome.Missing());
            }

            if (FailSetActive)
            {
                return Task.FromResult(UserUpdateOutcome.Fail(SetActiveErrors.ToArray()));
            }

            var index = _items.FindIndex(user => user.Id == id);

            if (index < 0)
            {
                return Task.FromResult(UserUpdateOutcome.Missing());
            }

            _items[index] = _items[index] with { IsActive = isActive };
            return Task.FromResult(UserUpdateOutcome.Ok());
        }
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

    public sealed record UpdateCall(Guid Id, string FullName, string Role, Guid? DepartmentId);

    public sealed record ActivationCall(Guid Id, bool IsActive);
}
