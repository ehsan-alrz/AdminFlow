using System.Security.Claims;
using AdminFlow.Application.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService authService) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var user = await authService.LoginAsync(request, ct);
        return user is null ? Unauthorized(new { message = "Invalid credentials." }) : Ok(user);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(claim, out var userId))
        {
            return Unauthorized();
        }

        var result = await authService.LogoutAsync(userId, ct);

        return result switch
        {
            LogoutResult.Succeeded => NoContent(),
            LogoutResult.UserNotFound => Unauthorized(),
            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new { message = "Sign-out could not revoke the session. Please try again." })
        };
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var id = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await authService.GetCurrentUserAsync(id, ct);
        return user is null ? Unauthorized() : Ok(user);
    }
}
