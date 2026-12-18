using System.Text.Json;
using AdminFlow.Application.Auditing;
using AdminFlow.Application.Transactions;
using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Authorization;
using AdminFlow.Domain.Common;
using AdminFlow.Domain.Transactions;

namespace AdminFlow.UnitTests.Application;

public class TransactionServiceTests
{
    private readonly FakeTransactionRepository _repository = new();
    private readonly FakeAuditWriter _audit = new();
    private readonly TransactionService _service;

    public TransactionServiceTests()
    {
        _service = new TransactionService(_repository, _audit);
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

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(new AuditActor(requester.UserId, requester.Email), audit.Actor);
        Assert.Equal(AuditActions.TransactionCreated, audit.Action);
        Assert.Equal(AuditEntityTypes.Transaction, audit.EntityType);
        Assert.Equal(result.Value.Id, audit.EntityId);
        Assert.Equal("Created transaction 'Purchase request'.", audit.Summary);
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
        Assert.Empty(_audit.Entries);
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
        Assert.Empty(_audit.Entries);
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
        Assert.Empty(_audit.Entries);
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

    [Fact]
    public async Task SetStatus_ApproveSubmitted_ReturnsApprovedAndSaves()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.True(result.Succeeded);
        Assert.Equal("Approved", result.Value!.Status);
        Assert.Equal(TransactionStatus.Approved, _repository.Items.Single().Status);
        Assert.Equal(1, _repository.UpdateCount);
        Assert.Equal(1, _repository.SaveCount);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(new AuditActor(requester.UserId, requester.Email), audit.Actor);
        Assert.Equal(AuditActions.TransactionApproved, audit.Action);
        Assert.Equal(AuditEntityTypes.Transaction, audit.EntityType);
        Assert.Equal(transaction.Id, audit.EntityId);
        Assert.Equal("Approved transaction 'Purchase request'.", audit.Summary);
    }

    [Fact]
    public async Task SetStatus_RejectSubmitted_ReturnsRejected()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: false, requester);

        Assert.True(result.Succeeded);
        Assert.Equal("Rejected", result.Value!.Status);
        Assert.Equal(TransactionStatus.Rejected, _repository.Items.Single().Status);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(new AuditActor(requester.UserId, requester.Email), audit.Actor);
        Assert.Equal(AuditActions.TransactionRejected, audit.Action);
        Assert.Equal(AuditEntityTypes.Transaction, audit.EntityType);
        Assert.Equal(transaction.Id, audit.EntityId);
        Assert.Equal("Rejected transaction 'Purchase request'.", audit.Summary);
    }

    [Fact]
    public async Task SetStatus_WhenConcurrentWriteWins_ReturnsConflict()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);
        _repository.FailNextSaveWithConcurrencyConflict = true;

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.Equal(TransactionError.Conflict, result.Error);
        Assert.Equal(1, _repository.UpdateCount);
        Assert.Equal(1, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_WhenAlreadyReviewed_ReturnsConflictWithoutSaving()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        transaction.Approve();
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.Equal(TransactionError.Conflict, result.Error);
        Assert.Equal(TransactionStatus.Approved, transaction.Status);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_WhenOutOfScope_ReturnsNotFoundWithoutSaving()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create("Other team", "Body", Guid.NewGuid(), Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.Equal(TransactionError.NotFound, result.Error);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_WithoutApprovePermission_ReturnsForbidden()
    {
        var requester = Request(Roles.Employee, Guid.NewGuid());
        var transaction = Transaction.Create("Mine", "Body", requester.UserId, requester.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_WhenMissing_ReturnsNotFound()
    {
        var result = await _service.SetStatusAsync(
            Guid.NewGuid(), approve: true, Request(Roles.SystemAdmin, departmentId: null));

        Assert.Equal(TransactionError.NotFound, result.Error);
    }

    [Fact]
    public async Task SetStatus_AsManager_CanApproveSameDepartmentTransaction()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), requester.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.True(result.Succeeded);
        Assert.Equal("Approved", result.Value!.Status);
        Assert.Equal(TransactionStatus.Approved, _repository.Items.Single().Status);
        Assert.Equal(1, _repository.UpdateCount);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task SetStatus_AsManager_CanReviewOwnTransactionFromAnotherDepartment()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create("Old request", "Body", requester.UserId, Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: false, requester);

        Assert.True(result.Succeeded);
        Assert.Equal("Rejected", result.Value!.Status);
    }

    [Fact]
    public async Task GetVisible_AsEmployee_ReturnsOnlyOwnTransactions()
    {
        var requester = Request(Roles.Employee, Guid.NewGuid());
        _repository.Seed(Transaction.Create("Mine", "Body", requester.UserId, requester.DepartmentId));
        _repository.Seed(Transaction.Create("Someone else", "Body", Guid.NewGuid(), requester.DepartmentId));

        var result = await _service.GetVisibleAsync(requester);

        Assert.True(result.Succeeded);
        Assert.Single(result.Value!);
        Assert.Equal("Mine", result.Value![0].Subject);
        Assert.Equal(requester.UserId, _repository.LastFilter!.CreatedByUserId);
        Assert.Null(_repository.LastFilter.DepartmentId);
    }

    [Fact]
    public async Task GetVisible_AsDepartmentManager_ReturnsDepartmentAndOwnTransactions()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        _repository.Seed(Transaction.Create("In department", "Body", Guid.NewGuid(), requester.DepartmentId));
        _repository.Seed(Transaction.Create("Other department", "Body", Guid.NewGuid(), Guid.NewGuid()));
        _repository.Seed(Transaction.Create("Own from old department", "Body", requester.UserId, Guid.NewGuid()));

        var result = await _service.GetVisibleAsync(requester);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Value!.Count);
        Assert.Contains(result.Value!, row => row.Subject == "In department");
        Assert.Contains(result.Value!, row => row.Subject == "Own from old department");
        Assert.DoesNotContain(result.Value!, row => row.Subject == "Other department");
        Assert.Equal(requester.UserId, _repository.LastFilter!.CreatedByUserId);
        Assert.Equal(requester.DepartmentId, _repository.LastFilter.DepartmentId);
    }

    [Fact]
    public async Task GetVisible_AsAuditor_ReturnsEverything()
    {
        var requester = Request(Roles.Auditor, departmentId: null);
        _repository.Seed(Transaction.Create("One", "Body", Guid.NewGuid(), Guid.NewGuid()));
        _repository.Seed(Transaction.Create("Two", "Body", Guid.NewGuid(), null));

        var result = await _service.GetVisibleAsync(requester);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Value!.Count);
        Assert.Null(_repository.LastFilter!.CreatedByUserId);
        Assert.Null(_repository.LastFilter.DepartmentId);
    }

    [Fact]
    public async Task Create_AsAuditor_ReturnsForbidden()
    {
        var requester = Request(Roles.Auditor, departmentId: null);

        var result = await _service.CreateAsync(
            new CreateTransactionRequest("Audit request", "Body"), requester);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Empty(_repository.Items);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task GetVisible_AsSystemAdmin_ReturnsEverything()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        _repository.Seed(Transaction.Create("One", "Body", Guid.NewGuid(), Guid.NewGuid()));
        _repository.Seed(Transaction.Create("Two", "Body", Guid.NewGuid(), null));

        var result = await _service.GetVisibleAsync(requester);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Value!.Count);
        Assert.Null(_repository.LastFilter!.CreatedByUserId);
        Assert.Null(_repository.LastFilter.DepartmentId);
    }

    [Fact]
    public async Task GetVisible_AsManagerWithoutDepartment_ReturnsOnlyOwnTransactions()
    {
        var requester = Request(Roles.DepartmentManager, departmentId: null);
        _repository.Seed(Transaction.Create("Mine", "Body", requester.UserId, Guid.NewGuid()));
        _repository.Seed(Transaction.Create("Someone else", "Body", Guid.NewGuid(), Guid.NewGuid()));

        var result = await _service.GetVisibleAsync(requester);

        Assert.True(result.Succeeded);
        Assert.Single(result.Value!);
        Assert.Equal("Mine", result.Value![0].Subject);
        Assert.Equal(requester.UserId, _repository.LastFilter!.CreatedByUserId);
        Assert.Null(_repository.LastFilter.DepartmentId);
        Assert.Equal(1, _repository.GetCallCount);
    }

    [Fact]
    public async Task GetVisible_WithoutReadPermission_ReturnsForbidden()
    {
        var result = await _service.GetVisibleAsync(new TransactionRequester(Guid.NewGuid(), null, ["Guest"], "guest@example.com"));

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(0, _repository.GetCallCount);
    }

    [Fact]
    public async Task GetById_AsEmployee_OwnTransaction_ReturnsIt()
    {
        var requester = Request(Roles.Employee, Guid.NewGuid());
        var transaction = Transaction.Create("Mine", "Body", requester.UserId, requester.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.True(result.Succeeded);
        Assert.Equal(transaction.Id, result.Value!.Id);
    }

    [Fact]
    public async Task GetById_AsEmployee_SomeoneElsesTransaction_ReturnsNotFound()
    {
        var requester = Request(Roles.Employee, Guid.NewGuid());
        var transaction = Transaction.Create("Not mine", "Body", Guid.NewGuid(), requester.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.Equal(TransactionError.NotFound, result.Error);
    }

    [Fact]
    public async Task GetById_AsManager_SameDepartment_ReturnsIt()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create("Team", "Body", Guid.NewGuid(), requester.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task GetById_AsManager_DifferentDepartment_ReturnsNotFound()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create("Other team", "Body", Guid.NewGuid(), Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.Equal(TransactionError.NotFound, result.Error);
    }

    [Fact]
    public async Task GetById_AsManager_OwnTransactionFromAnotherDepartment_ReturnsIt()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create("Old request", "Body", requester.UserId, Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task GetById_AsManagerWithoutDepartment_OwnTransaction_ReturnsIt()
    {
        var requester = Request(Roles.DepartmentManager, departmentId: null);
        var transaction = Transaction.Create("Mine", "Body", requester.UserId, Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task GetById_AsManagerWithoutDepartment_ReturnsNotFound()
    {
        var requester = Request(Roles.DepartmentManager, departmentId: null);
        var transaction = Transaction.Create("Any", "Body", Guid.NewGuid(), Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.Equal(TransactionError.NotFound, result.Error);
    }

    [Fact]
    public async Task GetById_AsSystemAdmin_ReturnsAnyTransaction()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Any", "Body", Guid.NewGuid(), Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.True(result.Succeeded);
        Assert.Equal(transaction.Id, result.Value!.Id);
    }

    [Fact]
    public async Task GetById_WhenMissing_ReturnsNotFound()
    {
        var result = await _service.GetByIdAsync(Guid.NewGuid(), Request(Roles.SystemAdmin, null));

        Assert.Equal(TransactionError.NotFound, result.Error);
    }

    [Fact]
    public async Task GetById_WithoutReadPermission_ReturnsForbidden()
    {
        var transaction = Transaction.Create("Any", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);

        var result = await _service.GetByIdAsync(
            transaction.Id, new TransactionRequester(Guid.NewGuid(), null, ["Guest"], "guest@example.com"));

        Assert.Equal(TransactionError.Forbidden, result.Error);
    }

    [Fact]
    public async Task GetVisible_WhenTheStoredTimestampHasNoKind_ReturnsItAsUtc()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Timestamp", "Body", requester.UserId, null);

        // EF materializes the UTC datetime2 column with DateTimeKind.Unspecified.
        StampCreatedAt(
            transaction, DateTime.SpecifyKind(transaction.CreatedAtUtc, DateTimeKind.Unspecified));
        _repository.Seed(transaction);

        var result = await _service.GetVisibleAsync(requester);

        Assert.True(result.Succeeded);
        var created = Assert.Single(result.Value!).CreatedAtUtc;
        Assert.Equal(DateTimeKind.Utc, created.Kind);
        Assert.EndsWith("Z\"", JsonSerializer.Serialize(created));
    }

    private static void StampCreatedAt(Transaction transaction, DateTime value) =>
        typeof(Entity)
            .GetProperty(nameof(Entity.CreatedAtUtc))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(transaction, [value]);

    private static TransactionRequester Request(string role, Guid? departmentId) =>
        new(Guid.NewGuid(), departmentId, [role], "requester@example.com");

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

    private sealed class FakeTransactionRepository : ITransactionRepository
    {
        private readonly List<Transaction> _items = [];

        public IReadOnlyList<Transaction> Items => _items;
        public int SaveCount { get; private set; }
        public int UpdateCount { get; private set; }
        public int GetCallCount { get; private set; }
        public bool FailNextSaveWithConcurrencyConflict { get; set; }
        public TransactionFilter? LastFilter { get; private set; }

        public void Seed(Transaction transaction) => _items.Add(transaction);

        public void Add(Transaction transaction) => _items.Add(transaction);

        public void Update(Transaction transaction) => UpdateCount++;

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            SaveCount++;
            if (FailNextSaveWithConcurrencyConflict)
            {
                FailNextSaveWithConcurrencyConflict = false;
                throw new ConcurrencyConflictException();
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Transaction>> GetAsync(
            TransactionFilter filter, CancellationToken ct = default)
        {
            GetCallCount++;
            LastFilter = filter;

            var query = _items.AsEnumerable();
            if (filter.CreatedByUserId is { } creator && filter.DepartmentId is { } department)
                query = query.Where(t => t.CreatedByUserId == creator || t.DepartmentId == department);
            else if (filter.CreatedByUserId is { } creatorOnly)
                query = query.Where(t => t.CreatedByUserId == creatorOnly);
            else if (filter.DepartmentId is { } departmentOnly)
                query = query.Where(t => t.DepartmentId == departmentOnly);

            return Task.FromResult<IReadOnlyList<Transaction>>(
                query.OrderByDescending(t => t.CreatedAtUtc).ThenBy(t => t.Id).ToList());
        }

        public Task<Transaction?> FindAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_items.SingleOrDefault(t => t.Id == id));
    }
}
