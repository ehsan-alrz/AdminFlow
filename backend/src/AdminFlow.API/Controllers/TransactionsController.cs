using System.Security.Claims;
using AdminFlow.API.Authorization;
using AdminFlow.Application.Auth;
using AdminFlow.Application.Transactions;
using AdminFlow.Domain.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AdminFlow.API.Controllers;

[ApiController]
[Route("api/transactions")]
[Authorize]
public class TransactionsController(
    ITransactionService transactionService,
    IAuthService authService) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.TransactionsRead)]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var requester = await ResolveRequesterAsync(ct);
        if (requester is null)
        {
            return Unauthorized();
        }

        var result = await transactionService.GetVisibleAsync(requester, ct);

        return result.Error switch
        {
            TransactionError.None => Ok(result.Value),
            TransactionError.Forbidden => ForbiddenResponse(result.Messages),
            _ => BadRequest(new { message = FirstMessage(result.Messages) })
        };
    }

    [HttpGet("inbox")]
    [RequirePermission(Permissions.TransactionsApprove)]
    public async Task<IActionResult> GetInbox(CancellationToken ct)
    {
        var requester = await ResolveRequesterAsync(ct);
        if (requester is null)
        {
            return Unauthorized();
        }

        var result = await transactionService.GetInboxAsync(requester, ct);

        return result.Error switch
        {
            TransactionError.None => Ok(result.Value),
            TransactionError.Forbidden => ForbiddenResponse(result.Messages),
            _ => BadRequest(new { message = FirstMessage(result.Messages) })
        };
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.TransactionsRead)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var requester = await ResolveRequesterAsync(ct);
        if (requester is null)
        {
            return Unauthorized();
        }

        var result = await transactionService.GetByIdAsync(id, requester, ct);

        return result.Error switch
        {
            TransactionError.None => Ok(result.Value),
            TransactionError.NotFound => NotFound(new { message = FirstMessage(result.Messages) }),
            TransactionError.Forbidden => ForbiddenResponse(result.Messages),
            _ => BadRequest(new { message = FirstMessage(result.Messages) })
        };
    }

    [HttpPost]
    [RequirePermission(Permissions.TransactionsCreate)]
    public async Task<IActionResult> Create(CreateTransactionRequest request, CancellationToken ct)
    {
        var requester = await ResolveRequesterAsync(ct);
        if (requester is null)
        {
            return Unauthorized();
        }

        var result = await transactionService.CreateAsync(request, requester, ct);

        return result.Error switch
        {
            TransactionError.None => Created($"/api/transactions/{result.Value!.Id}", result.Value),
            TransactionError.Forbidden => ForbiddenResponse(result.Messages),
            _ => BadRequest(new { message = FirstMessage(result.Messages) })
        };
    }

    [HttpPost("{id:guid}/approve")]
    [RequirePermission(Permissions.TransactionsApprove)]
    public Task<IActionResult> Approve(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewTransactionRequest? request,
        CancellationToken ct) =>
        SetStatusAsync(id, approve: true, request?.Comment, ct);

    [HttpPost("{id:guid}/reject")]
    [RequirePermission(Permissions.TransactionsApprove)]
    public Task<IActionResult> Reject(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewTransactionRequest? request,
        CancellationToken ct) =>
        SetStatusAsync(id, approve: false, request?.Comment, ct);

    private async Task<IActionResult> SetStatusAsync(
        Guid id, bool approve, string? comment, CancellationToken ct)
    {
        var requester = await ResolveRequesterAsync(ct);
        if (requester is null)
        {
            return Unauthorized();
        }

        var result = await transactionService.SetStatusAsync(
            id, approve, requester, comment, ct);

        return result.Error switch
        {
            TransactionError.None => Ok(result.Value),
            TransactionError.NotFound => NotFound(new { message = FirstMessage(result.Messages) }),
            TransactionError.Conflict => Conflict(new { message = FirstMessage(result.Messages) }),
            TransactionError.Forbidden => ForbiddenResponse(result.Messages),
            _ => BadRequest(new { message = FirstMessage(result.Messages) })
        };
    }

    private async Task<TransactionRequester?> ResolveRequesterAsync(CancellationToken ct)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(claim, out var userId))
        {
            return null;
        }

        var user = await authService.GetCurrentUserAsync(userId, ct);

        return user is null
            ? null
            : new TransactionRequester(user.Id, user.DepartmentId, user.Roles, user.Email);
    }

    private ObjectResult ForbiddenResponse(IReadOnlyList<string> messages) =>
        StatusCode(StatusCodes.Status403Forbidden, new { message = FirstMessage(messages) });

    private static string FirstMessage(IReadOnlyList<string> messages) =>
        messages.FirstOrDefault() ?? "The request could not be processed.";
}
