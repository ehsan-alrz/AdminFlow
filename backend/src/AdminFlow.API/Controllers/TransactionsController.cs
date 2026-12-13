using System.Security.Claims;
using AdminFlow.API.Authorization;
using AdminFlow.Application.Auth;
using AdminFlow.Application.Transactions;
using AdminFlow.Domain.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

[ApiController]
[Route("api/transactions")]
[Authorize]
public class TransactionsController(
    ITransactionService transactionService,
    IAuthService authService) : ControllerBase
{
    [HttpPost]
    [RequirePermission(Permissions.TransactionsCreate)]
    public async Task<IActionResult> Create(CreateTransactionRequest request, CancellationToken ct)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await authService.GetCurrentUserAsync(userId, ct);
        if (user is null)
        {
            return Unauthorized();
        }

        var result = await transactionService.CreateAsync(
            request,
            new TransactionRequester(user.Id, user.DepartmentId, user.Roles),
            ct);

        return result.Error switch
        {
            TransactionError.None => Created($"/api/transactions/{result.Value!.Id}", result.Value),
            TransactionError.Forbidden => StatusCode(
                StatusCodes.Status403Forbidden, new { message = FirstMessage(result) }),
            _ => BadRequest(new { message = FirstMessage(result) })
        };
    }

    private static string FirstMessage(TransactionResult<TransactionDto> result) =>
        result.Messages.FirstOrDefault() ?? "The request could not be processed.";
}
