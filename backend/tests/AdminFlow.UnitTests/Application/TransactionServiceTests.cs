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
        Assert.Equal("SystemAdminApproval", result.Value.CurrentStep);
        Assert.Equal(Roles.SystemAdmin, result.Value.AssignedRole);
        Assert.Null(result.Value.AssignedDepartmentId);
        Assert.Empty(result.Value.ReviewHistory);
        Assert.Null(result.Value.DepartmentId);
        Assert.Equal(requester.UserId, result.Value.CreatedByUserId);
        Assert.Single(_repository.Items);
        Assert.Equal(1, _repository.SaveCount);
        Assert.Equal(0, _repository.ReviewQueryCount);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(new AuditActor(requester.UserId, requester.Email), audit.Actor);
        Assert.Equal(AuditActions.TransactionCreated, audit.Action);
        Assert.Equal(AuditEntityTypes.Transaction, audit.EntityType);
        Assert.Equal(result.Value.Id, audit.EntityId);
        Assert.Equal("Created transaction 'Purchase request'.", audit.Summary);
    }

    [Fact]
    public async Task Create_AsDepartmentManager_StampsCallerDepartmentAndManagerStep()
    {
        var departmentId = Guid.NewGuid();
        var requester = Request(Roles.DepartmentManager, departmentId);

        var result = await _service.CreateAsync(
            new CreateTransactionRequest("Leave request", "Two days."), requester);

        Assert.True(result.Succeeded);
        Assert.Equal(departmentId, result.Value!.DepartmentId);
        Assert.Equal("DepartmentManagerReview", result.Value.CurrentStep);
        Assert.Equal(Roles.DepartmentManager, result.Value.AssignedRole);
        Assert.Equal(departmentId, result.Value.AssignedDepartmentId);
        Assert.Empty(result.Value.ReviewHistory);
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
    public async Task SetStatus_ApproveSubmitted_CompletesAndSavesReviewHistory()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.True(result.Succeeded);
        Assert.Equal("Approved", result.Value!.Status);
        Assert.Null(result.Value.CurrentStep);
        Assert.Null(result.Value.AssignedRole);
        Assert.Null(result.Value.AssignedDepartmentId);
        var review = Assert.Single(result.Value.ReviewHistory);
        Assert.Equal("SystemAdminApproval", review.Step);
        Assert.Equal("Approved", review.Decision);
        Assert.Null(review.Comment);
        Assert.Equal(requester.UserId, review.ReviewerUserId);
        Assert.Equal(DateTimeKind.Utc, review.ReviewedAtUtc.Kind);
        Assert.Equal(TransactionStatus.Approved, _repository.Items.Single().Status);
        Assert.Null(_repository.Items.Single().CurrentStep);
        Assert.Equal(1, _repository.UpdateCount);
        Assert.Equal(1, _repository.AddReviewCount);
        Assert.Equal(1, _repository.SaveCount);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(new AuditActor(requester.UserId, requester.Email), audit.Actor);
        Assert.Equal(AuditActions.TransactionApproved, audit.Action);
        Assert.Equal(AuditEntityTypes.Transaction, audit.EntityType);
        Assert.Equal(transaction.Id, audit.EntityId);
        Assert.Equal("Approved transaction 'Purchase request'.", audit.Summary);
    }

    [Fact]
    public async Task SetStatus_RejectSubmitted_ReturnsRejectedAndRecordsStep()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: false, requester);

        Assert.True(result.Succeeded);
        Assert.Equal("Rejected", result.Value!.Status);
        Assert.Null(result.Value.CurrentStep);
        Assert.Null(result.Value.AssignedRole);
        var review = Assert.Single(result.Value.ReviewHistory);
        Assert.Equal("SystemAdminApproval", review.Step);
        Assert.Equal("Rejected", review.Decision);
        Assert.Null(review.Comment);
        Assert.Equal(TransactionStatus.Rejected, _repository.Items.Single().Status);
        Assert.Equal(1, _repository.AddReviewCount);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(new AuditActor(requester.UserId, requester.Email), audit.Actor);
        Assert.Equal(AuditActions.TransactionRejected, audit.Action);
        Assert.Equal(AuditEntityTypes.Transaction, audit.EntityType);
        Assert.Equal(transaction.Id, audit.EntityId);
        Assert.Equal("Rejected transaction 'Purchase request'.", audit.Summary);
    }

    [Fact]
    public async Task SetStatus_AsManager_ApprovingAdvancesToSystemAdminApproval()
    {
        var manager = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), manager.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, manager);

        Assert.True(result.Succeeded);
        Assert.Equal("Submitted", result.Value!.Status);
        Assert.Equal("SystemAdminApproval", result.Value.CurrentStep);
        Assert.Equal(Roles.SystemAdmin, result.Value.AssignedRole);
        Assert.Null(result.Value.AssignedDepartmentId);
        var review = Assert.Single(result.Value.ReviewHistory);
        Assert.Equal("DepartmentManagerReview", review.Step);
        Assert.Equal("Approved", review.Decision);
        Assert.Equal(manager.UserId, review.ReviewerUserId);
        Assert.Equal(TransactionStatus.Submitted, _repository.Items.Single().Status);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, _repository.Items.Single().CurrentStep);
        Assert.Equal(1, _repository.UpdateCount);
        Assert.Equal(1, _repository.AddReviewCount);
        Assert.Equal(1, _repository.SaveCount);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(new AuditActor(manager.UserId, manager.Email), audit.Actor);
        Assert.Equal(AuditActions.TransactionStepApproved, audit.Action);
        Assert.Equal(AuditEntityTypes.Transaction, audit.EntityType);
        Assert.Equal(transaction.Id, audit.EntityId);
        Assert.Equal(
            "Approved DepartmentManagerReview step for transaction 'Team request'.",
            audit.Summary);
    }

    [Fact]
    public async Task SetStatus_AsManagerAndThenAdmin_CompletesTwoStepChain()
    {
        var manager = Request(Roles.DepartmentManager, Guid.NewGuid());
        var admin = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), manager.DepartmentId);
        _repository.Seed(transaction);

        var first = await _service.SetStatusAsync(transaction.Id, approve: true, manager);
        var second = await _service.SetStatusAsync(transaction.Id, approve: true, admin);

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        Assert.Equal("Approved", second.Value!.Status);
        Assert.Null(second.Value.CurrentStep);
        Assert.Null(second.Value.AssignedRole);
        Assert.Equal(2, second.Value.ReviewHistory.Count);
        Assert.Equal("DepartmentManagerReview", second.Value.ReviewHistory[0].Step);
        Assert.Equal("Approved", second.Value.ReviewHistory[0].Decision);
        Assert.Equal(manager.UserId, second.Value.ReviewHistory[0].ReviewerUserId);
        Assert.Equal("SystemAdminApproval", second.Value.ReviewHistory[1].Step);
        Assert.Equal("Approved", second.Value.ReviewHistory[1].Decision);
        Assert.Equal(admin.UserId, second.Value.ReviewHistory[1].ReviewerUserId);
        Assert.Equal(2, _repository.UpdateCount);
        Assert.Equal(2, _repository.AddReviewCount);
        Assert.Equal(2, _repository.SaveCount);
        Assert.Equal(2, _audit.Entries.Count);
        Assert.Equal(AuditActions.TransactionStepApproved, _audit.Entries[0].Action);
        Assert.Equal(AuditActions.TransactionApproved, _audit.Entries[1].Action);
        Assert.Equal("Approved transaction 'Team request'.", _audit.Entries[1].Summary);
    }

    [Fact]
    public async Task SetStatus_AsManager_RejectAtManagerStepEndsWorkflow()
    {
        var manager = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), manager.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: false, manager);

        Assert.True(result.Succeeded);
        Assert.Equal("Rejected", result.Value!.Status);
        Assert.Null(result.Value.CurrentStep);
        var review = Assert.Single(result.Value.ReviewHistory);
        Assert.Equal("DepartmentManagerReview", review.Step);
        Assert.Equal("Rejected", review.Decision);
        Assert.Single(_audit.Entries);
        Assert.Equal(AuditActions.TransactionRejected, _audit.Entries[0].Action);
    }

    [Fact]
    public async Task SetStatus_AsAdmin_RejectAtAdminStepRecordsSecondReview()
    {
        var manager = Request(Roles.DepartmentManager, Guid.NewGuid());
        var admin = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), manager.DepartmentId);
        _repository.Seed(transaction);
        await _service.SetStatusAsync(transaction.Id, approve: true, manager);

        var result = await _service.SetStatusAsync(transaction.Id, approve: false, admin);

        Assert.True(result.Succeeded);
        Assert.Equal("Rejected", result.Value!.Status);
        Assert.Null(result.Value.CurrentStep);
        Assert.Equal(2, result.Value.ReviewHistory.Count);
        Assert.Equal("DepartmentManagerReview", result.Value.ReviewHistory[0].Step);
        Assert.Equal("SystemAdminApproval", result.Value.ReviewHistory[1].Step);
        Assert.Equal("Rejected", result.Value.ReviewHistory[1].Decision);
        Assert.Equal(admin.UserId, result.Value.ReviewHistory[1].ReviewerUserId);
        Assert.Equal(2, _audit.Entries.Count);
        Assert.Equal(AuditActions.TransactionStepApproved, _audit.Entries[0].Action);
        Assert.Equal(AuditActions.TransactionRejected, _audit.Entries[1].Action);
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
        transaction.Approve(Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.Equal(TransactionError.Conflict, result.Error);
        Assert.Equal(TransactionStatus.Approved, transaction.Status);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_WhenRejected_ReturnsConflictWithoutSaving()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), requester.DepartmentId);
        transaction.Reject(Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.Equal(TransactionError.Conflict, result.Error);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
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
        Assert.Equal(0, _repository.AddReviewCount);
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
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_AsAuditor_ReturnsForbidden()
    {
        var requester = Request(Roles.Auditor, departmentId: null);
        var transaction = Transaction.Create("Any", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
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
    public async Task SetStatus_AsManager_OwnTransactionFromAnotherDepartmentReturnsForbidden()
    {
        var requester = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Old request", "Body", requester.UserId, Guid.NewGuid());
        _repository.Seed(transaction);
        Assert.NotNull(await _service.GetByIdAsync(transaction.Id, requester));

        var result = await _service.SetStatusAsync(transaction.Id, approve: false, requester);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_AsManagerWithoutDepartment_OwnDepartmentTransactionReturnsForbidden()
    {
        var requester = Request(Roles.DepartmentManager, departmentId: null);
        var transaction = Transaction.Create(
            "Old request", "Body", requester.UserId, Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, requester);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_AsSystemAdminAtManagerStep_ReturnsForbiddenWithoutSaving()
    {
        var admin = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Team request", "Body", Guid.NewGuid(), Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, admin);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_AsDualRoleAdminAndManagerAtManagerStep_ReturnsForbiddenWithoutSaving()
    {
        var departmentId = Guid.NewGuid();
        var dualRole = Request([Roles.DepartmentManager, Roles.SystemAdmin], departmentId);
        var transaction = Transaction.Create("Team request", "Body", Guid.NewGuid(), departmentId);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, dualRole);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_AsManagerAtAdminStep_ReturnsForbiddenWithoutSaving()
    {
        var manager = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), manager.DepartmentId);
        transaction.Approve(Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(transaction.Id, approve: true, manager);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, transaction.CurrentStep);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_AsManager_ApproveWithComment_ReturnsTrimmedCommentInHistory()
    {
        var manager = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), manager.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(
            transaction.Id,
            approve: true,
            manager,
            comment: "  Looks good.\nProceed to admin.  ");

        Assert.True(result.Succeeded);
        Assert.Equal("Submitted", result.Value!.Status);
        Assert.Equal("SystemAdminApproval", result.Value.CurrentStep);
        var review = Assert.Single(result.Value.ReviewHistory);
        Assert.Equal("DepartmentManagerReview", review.Step);
        Assert.Equal("Approved", review.Decision);
        Assert.Equal("Looks good.\nProceed to admin.", review.Comment);
        Assert.Equal(1, _repository.UpdateCount);
        Assert.Equal(1, _repository.AddReviewCount);
        Assert.Equal(1, _repository.SaveCount);
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_AsAdmin_ApproveWithBlankComment_StoresNullComment()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(
            transaction.Id, approve: true, requester, comment: "   \t  ");

        Assert.True(result.Succeeded);
        var review = Assert.Single(result.Value!.ReviewHistory);
        Assert.Equal("Approved", review.Decision);
        Assert.Null(review.Comment);
        Assert.Equal(1, _repository.AddReviewCount);
    }

    [Fact]
    public async Task SetStatus_AsManager_RejectWithComment_ReturnsTrimmedCommentInHistory()
    {
        var manager = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), manager.DepartmentId);
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(
            transaction.Id, approve: false, manager, comment: "  Missing receipt.  ");

        Assert.True(result.Succeeded);
        Assert.Equal("Rejected", result.Value!.Status);
        var review = Assert.Single(result.Value.ReviewHistory);
        Assert.Equal("Rejected", review.Decision);
        Assert.Equal("Missing receipt.", review.Comment);
        Assert.Equal(1, _repository.AddReviewCount);
        Assert.Equal(1, _repository.SaveCount);
        Assert.Equal(AuditActions.TransactionRejected, Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task SetStatus_ApproveWithOverlongComment_ReturnsValidationWithoutSaving()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);
        var comment = new string('a', TransactionReview.CommentMaxLength + 1);

        var result = await _service.SetStatusAsync(
            transaction.Id, approve: true, requester, comment: comment);

        Assert.Equal(TransactionError.Validation, result.Error);
        Assert.Contains(result.Messages, message => message.Contains("1000"));
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.SystemAdminApproval, transaction.CurrentStep);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_RejectWithOverlongComment_ReturnsValidationWithoutSaving()
    {
        var manager = Request(Roles.DepartmentManager, Guid.NewGuid());
        var transaction = Transaction.Create(
            "Team request", "Body", Guid.NewGuid(), manager.DepartmentId);
        _repository.Seed(transaction);
        var comment = new string('a', TransactionReview.CommentMaxLength + 1);

        var result = await _service.SetStatusAsync(
            transaction.Id, approve: false, manager, comment: comment);

        Assert.Equal(TransactionError.Validation, result.Error);
        Assert.Contains(result.Messages, message => message.Contains("1000"));
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
        Assert.Null(transaction.UpdatedAtUtc);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_WhenAlreadyReviewedWithComment_ReturnsConflictWithoutSavingComment()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Purchase request", "Body", Guid.NewGuid(), null);
        transaction.Approve(Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(
            transaction.Id, approve: true, requester, comment: "  Too late.  ");

        Assert.Equal(TransactionError.Conflict, result.Error);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task SetStatus_WhenNotAssignedWithComment_ReturnsForbiddenWithoutSavingComment()
    {
        var admin = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Team request", "Body", Guid.NewGuid(), Guid.NewGuid());
        _repository.Seed(transaction);

        var result = await _service.SetStatusAsync(
            transaction.Id, approve: true, admin, comment: "  Not mine to approve.  ");

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(TransactionStatus.Submitted, transaction.Status);
        Assert.Equal(TransactionWorkflowStep.DepartmentManagerReview, transaction.CurrentStep);
        Assert.Equal(0, _repository.UpdateCount);
        Assert.Equal(0, _repository.AddReviewCount);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task GetVisible_AsEmployee_ReturnsOnlyOwnTransactionsWithWorkflowFields()
    {
        var requester = Request(Roles.Employee, Guid.NewGuid());
        _repository.Seed(Transaction.Create("Mine", "Body", requester.UserId, requester.DepartmentId));
        _repository.Seed(Transaction.Create("Someone else", "Body", Guid.NewGuid(), requester.DepartmentId));

        var result = await _service.GetVisibleAsync(requester);

        Assert.True(result.Succeeded);
        var row = Assert.Single(result.Value!);
        Assert.Equal("Mine", row.Subject);
        Assert.Equal("DepartmentManagerReview", row.CurrentStep);
        Assert.Equal(Roles.DepartmentManager, row.AssignedRole);
        Assert.Equal(requester.DepartmentId, row.AssignedDepartmentId);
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
        Assert.Equal("DepartmentManagerReview", result.Value.CurrentStep);
        Assert.Equal(Roles.DepartmentManager, result.Value.AssignedRole);
        Assert.Equal(requester.DepartmentId, result.Value.AssignedDepartmentId);
        Assert.Empty(result.Value.ReviewHistory);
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
    public async Task GetById_IncludesReviewHistoryChronologically()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Team request", "Body", Guid.NewGuid(), Guid.NewGuid());
        _repository.Seed(transaction);
        var managerReview = TransactionReview.Create(
            transaction.Id,
            TransactionWorkflowStep.DepartmentManagerReview,
            TransactionReviewDecision.Approved,
            Guid.NewGuid(),
            new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc));
        var adminReview = TransactionReview.Create(
            transaction.Id,
            TransactionWorkflowStep.SystemAdminApproval,
            TransactionReviewDecision.Approved,
            Guid.NewGuid(),
            new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc));
        _repository.SeedReview(adminReview);
        _repository.SeedReview(managerReview);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Value!.ReviewHistory.Count);
        Assert.Equal("DepartmentManagerReview", result.Value.ReviewHistory[0].Step);
        Assert.Equal("Approved", result.Value.ReviewHistory[0].Decision);
        Assert.Equal(managerReview.ReviewerUserId, result.Value.ReviewHistory[0].ReviewerUserId);
        Assert.Equal(
            new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc),
            result.Value.ReviewHistory[0].ReviewedAtUtc);
        Assert.Equal("SystemAdminApproval", result.Value.ReviewHistory[1].Step);
        Assert.Equal(adminReview.ReviewerUserId, result.Value.ReviewHistory[1].ReviewerUserId);
        Assert.Equal(DateTimeKind.Utc, result.Value.ReviewHistory[0].ReviewedAtUtc.Kind);
    }

    [Fact]
    public async Task GetById_WhenStoredReviewTimestampHasNoKind_SerializesItAsUtc()
    {
        var requester = Request(Roles.SystemAdmin, departmentId: null);
        var transaction = Transaction.Create("Any", "Body", Guid.NewGuid(), null);
        _repository.Seed(transaction);
        var review = TransactionReview.Create(
            transaction.Id,
            TransactionWorkflowStep.SystemAdminApproval,
            TransactionReviewDecision.Approved,
            requester.UserId,
            new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc));
        StampReviewedAt(
            review, DateTime.SpecifyKind(review.ReviewedAtUtc, DateTimeKind.Unspecified));
        _repository.SeedReview(review);

        var result = await _service.GetByIdAsync(transaction.Id, requester);

        Assert.True(result.Succeeded);
        var reviewedAt = Assert.Single(result.Value!.ReviewHistory).ReviewedAtUtc;
        Assert.Equal(DateTimeKind.Utc, reviewedAt.Kind);
        Assert.EndsWith("Z\"", JsonSerializer.Serialize(reviewedAt));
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

    [Fact]
    public async Task GetInbox_AsManager_ReturnsOnlyDepartmentManagerStepInOwnDepartment()
    {
        var departmentId = Guid.NewGuid();
        var manager = Request(Roles.DepartmentManager, departmentId);
        var otherDepartmentId = Guid.NewGuid();
        var pendingInDepartment = Transaction.Create(
            "Pending in my department", "Body", Guid.NewGuid(), departmentId);
        var pendingOtherDepartment = Transaction.Create(
            "Pending in other department", "Body", Guid.NewGuid(), otherDepartmentId);
        var adminStep = Transaction.Create(
            "Already with admin", "Body", Guid.NewGuid(), departmentId);
        adminStep.Approve(Guid.NewGuid());
        var completed = Transaction.Create(
            "Completed", "Body", Guid.NewGuid(), departmentId);
        completed.Reject(Guid.NewGuid());
        var ownFromOtherDepartment = Transaction.Create(
            "My old request", "Body", manager.UserId, otherDepartmentId);
        _repository.Seed(pendingInDepartment);
        _repository.Seed(pendingOtherDepartment);
        _repository.Seed(adminStep);
        _repository.Seed(completed);
        _repository.Seed(ownFromOtherDepartment);

        var result = await _service.GetInboxAsync(manager);

        Assert.True(result.Succeeded);
        var row = Assert.Single(result.Value!);
        Assert.Equal(pendingInDepartment.Id, row.Id);
        Assert.Equal("DepartmentManagerReview", row.CurrentStep);
        Assert.Equal(Roles.DepartmentManager, row.AssignedRole);
        Assert.Equal(departmentId, row.AssignedDepartmentId);
        Assert.Equal(
            new TransactionInboxFilter(
                TransactionWorkflowStep.DepartmentManagerReview, departmentId),
            _repository.LastInboxFilter);
        Assert.Equal(1, _repository.GetInboxCallCount);
    }

    [Fact]
    public async Task GetInbox_AsManagerWithoutDepartment_ReturnsEmptyWithoutQueryingRepository()
    {
        var manager = Request(Roles.DepartmentManager, departmentId: null);
        _repository.Seed(Transaction.Create("Any", "Body", Guid.NewGuid(), Guid.NewGuid()));

        var result = await _service.GetInboxAsync(manager);

        Assert.True(result.Succeeded);
        Assert.Empty(result.Value!);
        Assert.Equal(0, _repository.GetInboxCallCount);
        Assert.Null(_repository.LastInboxFilter);
    }

    [Fact]
    public async Task GetInbox_AsSystemAdmin_ReturnsOnlyAdminStepNewestFirst()
    {
        var admin = Request(Roles.SystemAdmin, departmentId: null);
        var olderNoDepartment = Transaction.Create("Older no department", "Body", Guid.NewGuid(), null);
        StampCreatedAt(olderNoDepartment, Moment(1));
        var managerStep = Transaction.Create("Still with manager", "Body", Guid.NewGuid(), Guid.NewGuid());
        StampCreatedAt(managerStep, Moment(2));
        var newerDepartment = Transaction.Create("Newer after manager", "Body", Guid.NewGuid(), Guid.NewGuid());
        StampCreatedAt(newerDepartment, Moment(3));
        newerDepartment.Approve(Guid.NewGuid());
        var completed = Transaction.Create("Completed", "Body", Guid.NewGuid(), null);
        StampCreatedAt(completed, Moment(4));
        completed.Approve(Guid.NewGuid());
        _repository.Seed(olderNoDepartment);
        _repository.Seed(managerStep);
        _repository.Seed(newerDepartment);
        _repository.Seed(completed);

        var result = await _service.GetInboxAsync(admin);

        Assert.True(result.Succeeded);
        Assert.Equal(
            new[] { "Newer after manager", "Older no department" },
            result.Value!.Select(row => row.Subject));
        Assert.All(result.Value!, row =>
        {
            Assert.Equal("SystemAdminApproval", row.CurrentStep);
            Assert.Equal(Roles.SystemAdmin, row.AssignedRole);
            Assert.Null(row.AssignedDepartmentId);
        });
        Assert.Equal(
            new TransactionInboxFilter(TransactionWorkflowStep.SystemAdminApproval, null),
            _repository.LastInboxFilter);
    }

    [Fact]
    public async Task GetInbox_AsDualRoleAdminAndManager_ReturnsOnlyAdminStep()
    {
        var departmentId = Guid.NewGuid();
        var dualRole = Request([Roles.DepartmentManager, Roles.SystemAdmin], departmentId);
        var managerStepInOwnDepartment = Transaction.Create(
            "Still with manager", "Body", Guid.NewGuid(), departmentId);
        var adminStep = Transaction.Create("With admin", "Body", Guid.NewGuid(), null);
        _repository.Seed(managerStepInOwnDepartment);
        _repository.Seed(adminStep);

        var result = await _service.GetInboxAsync(dualRole);

        Assert.True(result.Succeeded);
        var row = Assert.Single(result.Value!);
        Assert.Equal(adminStep.Id, row.Id);
        Assert.Equal("SystemAdminApproval", row.CurrentStep);
        Assert.Equal(Roles.SystemAdmin, row.AssignedRole);
        Assert.Null(row.AssignedDepartmentId);
        Assert.Equal(
            new TransactionInboxFilter(TransactionWorkflowStep.SystemAdminApproval, null),
            _repository.LastInboxFilter);
    }

    [Fact]
    public async Task GetInbox_WithoutApprovePermission_ReturnsForbidden()
    {
        var employee = Request(Roles.Employee, Guid.NewGuid());

        var result = await _service.GetInboxAsync(employee);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(0, _repository.GetInboxCallCount);
    }

    [Fact]
    public async Task GetInbox_AsAuditor_ReturnsForbidden()
    {
        var auditor = Request(Roles.Auditor, departmentId: null);

        var result = await _service.GetInboxAsync(auditor);

        Assert.Equal(TransactionError.Forbidden, result.Error);
        Assert.Equal(0, _repository.GetInboxCallCount);
    }

    private static DateTime Moment(int minuteOffset) =>
        new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(minuteOffset);

    private static void StampCreatedAt(Transaction transaction, DateTime value) =>
        typeof(Entity)
            .GetProperty(nameof(Entity.CreatedAtUtc))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(transaction, [value]);

    private static void StampReviewedAt(TransactionReview review, DateTime value) =>
        typeof(TransactionReview)
            .GetProperty(nameof(TransactionReview.ReviewedAtUtc))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(review, [value]);

    private static TransactionRequester Request(string role, Guid? departmentId) =>
        Request([role], departmentId);

    private static TransactionRequester Request(
        IReadOnlyCollection<string> roles, Guid? departmentId) =>
        new(Guid.NewGuid(), departmentId, roles, "requester@example.com");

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
        private readonly List<TransactionReview> _reviews = [];

        public IReadOnlyList<Transaction> Items => _items;
        public int SaveCount { get; private set; }
        public int UpdateCount { get; private set; }
        public int AddReviewCount { get; private set; }
        public int GetCallCount { get; private set; }
        public int ReviewQueryCount { get; private set; }
        public int GetInboxCallCount { get; private set; }
        public bool FailNextSaveWithConcurrencyConflict { get; set; }
        public TransactionFilter? LastFilter { get; private set; }
        public TransactionInboxFilter? LastInboxFilter { get; private set; }

        public void Seed(Transaction transaction) => _items.Add(transaction);

        public void SeedReview(TransactionReview review) => _reviews.Add(review);

        public void Add(Transaction transaction) => _items.Add(transaction);

        public void Update(Transaction transaction) => UpdateCount++;

        public void AddReview(TransactionReview review)
        {
            AddReviewCount++;
            _reviews.Add(review);
        }

        public Task<IReadOnlyList<TransactionReview>> GetReviewsAsync(
            Guid transactionId, CancellationToken ct = default)
        {
            ReviewQueryCount++;
            IReadOnlyList<TransactionReview> rows = _reviews
                .Where(review => review.TransactionId == transactionId)
                .OrderBy(review => review.ReviewedAtUtc)
                .ThenBy(review => review.Step)
                .ThenBy(review => review.Id)
                .ToList();
            return Task.FromResult(rows);
        }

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
                query.OrderByDescending(t => t.CreatedAtUtc).ThenBy(t => t.Id).Take(50).ToList());
        }

        public Task<IReadOnlyList<Transaction>> GetInboxAsync(
            TransactionInboxFilter filter, CancellationToken ct = default)
        {
            GetInboxCallCount++;
            LastInboxFilter = filter;

            var query = _items.Where(t =>
                t.Status == TransactionStatus.Submitted &&
                t.CurrentStep == filter.Step);

            if (filter.DepartmentId is { } departmentId)
                query = query.Where(t => t.DepartmentId == departmentId);

            return Task.FromResult<IReadOnlyList<Transaction>>(
                query
                    .OrderByDescending(t => t.CreatedAtUtc)
                    .ThenBy(t => t.Id)
                    .Take(50)
                    .ToList());
        }

        public Task<Transaction?> FindAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_items.SingleOrDefault(t => t.Id == id));
    }
}
