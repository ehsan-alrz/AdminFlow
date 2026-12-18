using System.Security.Claims;
using AdminFlow.API.Authorization;
using AdminFlow.Application.Auditing;
using AdminFlow.Application.Auth;
using AdminFlow.Application.Users;
using AdminFlow.Domain.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public class UsersController(
    IUserService userService,
    IAuthService authService) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.UsersManage)]
    public async Task<IActionResult> GetAll(CancellationToken ct) =>
        Ok(await userService.ListAsync(ct));

    [HttpPost]
    [RequirePermission(Permissions.UsersManage)]
    public async Task<IActionResult> Create(CreateUserRequest request, CancellationToken ct)
    {
        var actor = await ResolveActorAsync(ct);
        if (actor is null)
        {
            return Unauthorized();
        }

        var result = await userService.CreateAsync(request, actor, ct);

        return result.Error switch
        {
            UserError.None => Created($"/api/users/{result.Value!.Id}", result.Value),
            UserError.Conflict => Conflict(new { message = FirstMessage(result) }),
            UserError.Forbidden => StatusCode(StatusCodes.Status403Forbidden),
            _ => BadRequest(new { message = FirstMessage(result) })
        };
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.UsersManage)]
    public async Task<IActionResult> Update(
        Guid id, UpdateUserRequest request, CancellationToken ct)
    {
        var actor = await ResolveActorAsync(ct);
        if (actor is null)
        {
            return Unauthorized();
        }

        var result = await userService.UpdateAsync(id, request, actor, ct);
        return ToResponse(result);
    }

    [HttpPost("{id:guid}/activate")]
    [RequirePermission(Permissions.UsersManage)]
    public Task<IActionResult> Activate(Guid id, CancellationToken ct) =>
        SetActiveAsync(id, isActive: true, ct);

    [HttpPost("{id:guid}/deactivate")]
    [RequirePermission(Permissions.UsersManage)]
    public Task<IActionResult> Deactivate(Guid id, CancellationToken ct) =>
        SetActiveAsync(id, isActive: false, ct);

    private async Task<IActionResult> SetActiveAsync(Guid id, bool isActive, CancellationToken ct)
    {
        var actor = await ResolveActorAsync(ct);
        if (actor is null)
        {
            return Unauthorized();
        }

        var result = await userService.SetActiveAsync(id, isActive, actor, ct);
        return ToResponse(result);
    }

    private async Task<AuditActor?> ResolveActorAsync(CancellationToken ct)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(claim, out var userId))
        {
            return null;
        }

        var user = await authService.GetCurrentUserAsync(userId, ct);
        return user is null ? null : new AuditActor(user.Id, user.Email);
    }

    private IActionResult ToResponse(UserResult<UserSummaryDto> result) =>
        result.Error switch
        {
            UserError.None => Ok(result.Value),
            UserError.NotFound => NotFound(new { message = FirstMessage(result) }),
            UserError.Conflict => Conflict(new { message = FirstMessage(result) }),
            UserError.Forbidden => StatusCode(StatusCodes.Status403Forbidden),
            _ => BadRequest(new { message = FirstMessage(result) })
        };

    private static string FirstMessage(UserResult<UserSummaryDto> result) =>
        result.Messages.FirstOrDefault() ?? "The request could not be processed.";
}
