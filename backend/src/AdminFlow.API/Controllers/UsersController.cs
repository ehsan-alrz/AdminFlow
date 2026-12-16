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

    private static string FirstMessage(UserResult<UserSummaryDto> result) =>
        result.Messages.FirstOrDefault() ?? "The request could not be processed.";
}
