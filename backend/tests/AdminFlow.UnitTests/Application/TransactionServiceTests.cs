using AdminFlow.Application.Transactions;
using AdminFlow.Domain.Authorization;
using AdminFlow.Domain.Transactions;

namespace AdminFlow.UnitTests.Application;

public class TransactionServiceTests
{
    private readonly FakeTransactionRepository _repository = new();
    private readonly TransactionService _service;

    public TransactionServiceTests()
    {
        _service = new TransactionService(_repository);
    }

    [Fact]
    public async Task Create_AsSystemAdminWithoutDepartment_SucceedsAndLeavesDepartmentEmpty()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);

        var result = await _service.CreateAsync(
            new CreateTransactionRequest("Purchase request", "Please approve."), requester);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value);
        Assert.Equal("Purchase request", result.Value!.Subject);
        Assert.Equal("Submitted", result.Value.Status);
        Assert.Null(result.Value.DepartmentId);
        Assert.Equal(requester.UserId, result.Value.CreatedByUserId);
        Assert.Single(_repository.Items);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task Create_AsDepartmentManager_StampsCallerDepartment()
    {
        var departmentId = Guid.NewGuid();
        var requester = Request(Roles.DepartmentManager, departmentId);

        var result = await _service.CreateAsync(
            new CreateTransactionRequest("Leave request", "Two days."), requester);

        Assert.True(result.Succeeded);
        Assert.Equal(departmentId, result.Value!.DepartmentId);
    }

    [Fact]
    public async Task Create_WithOwnScopeAndNoDepartment_ReturnsValidation()
    {
        var requester = Request(Roles.Employee, departmentId: null);

        var result = await _service.CreateAsync(
            new CreateTransactionRequest("Request", "Body"), requester);

        Assert.Equal(TransactionError.Validation, result.Error);
        Assert.NotEmpty(result.Messages);
        Assert.Empty(_repository.Items);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task Create_WithoutCreatePermission_ReturnsForbidden()
    {
        var requester = Request(Roles.Auditor, Guid.NewGuid());

        var result = await _service.CreateAsync(
            new CreateTransactionRequest("Request", "Body"), requester);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Empty(_repository.Items);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task Create_WithBlankSubject_ReturnsValidationAndDoesNotSave()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);

        var result = await _service.CreateAsync(
            new CreateTransactionRequest("   ", "Body"), requester);

        Assert.Equal(TransactionError.Validation, result.Error);
        Assert.Empty(_repository.Items);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task Create_WithOverlongBody_ReturnsValidationAndDoesNotSave()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var body = new string('a', Transaction.BodyMaxLength + 1);

        var result = await _service.CreateAsync(
            new CreateTransactionRequest("Subject", body), requester);

        Assert.Equal(TransactionError.Validation, result.Error);
        Assert.Empty(_repository.Items);
        Assert.Equal(0, _repository.SaveCount);
    }

    private static TransactionRequester Request(string role, Guid? departmentId) =>
        new(Guid.NewGuid(), departmentId, [role]);

    private sealed class FakeTransactionRepository : ITransactionRepository
    {
        private readonly List<Transaction> _items = [];

        public IReadOnlyList<Transaction> Items => _items;
        public int SaveCount { get; private set; }

        public void Add(Transaction transaction) => _items.Add(transaction);

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
