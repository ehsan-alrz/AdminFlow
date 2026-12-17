using System.Security.Claims;
using AdminFlow.API.Authorization;
using AdminFlow.Application.Users;
using AdminFlow.Domain.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public class UsersController(IUserService userService) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.UsersManage)]
    public async Task<IActionResult> GetAll(CancellationToken ct) =>
        Ok(await userService.ListAsync(ct));

    [HttpPost]
    [RequirePermission(Permissions.UsersManage)]
    public async Task<IActionResult> Create(CreateUserRequest request, CancellationToken ct)
    {
        var result = await userService.CreateAsync(request, ct);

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
        var result = await userService.UpdateAsync(id, request, ct);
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
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var requesterId))
        {
            return Unauthorized();
        }

        var result = await userService.SetActiveAsync(id, isActive, requesterId, ct);
        return ToResponse(result);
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
