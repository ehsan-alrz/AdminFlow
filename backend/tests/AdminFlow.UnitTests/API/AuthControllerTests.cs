using System.Security.Claims;
using System.Text.Json;
using AdminFlow.API.Controllers;
using AdminFlow.Application.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.UnitTests.API;

public sealed class AuthControllerTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Logout_WhenServiceSucceeds_ReturnsNoContentForTheSessionUser()
    {
        var service = new FakeAuthService(LogoutResult.Succeeded);
        var controller = CreateController(UserId.ToString(), service);

        var result = await controller.Logout(CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(1, service.LogoutCallCount);
        Assert.Equal(UserId, service.LastUserId);
    }

    [Fact]
    public async Task Logout_WhenServiceReportsUserNotFound_ReturnsUnauthorized()
    {
        var service = new FakeAuthService(LogoutResult.UserNotFound);
        var controller = CreateController(UserId.ToString(), service);

        var result = await controller.Logout(CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
        Assert.Equal(1, service.LogoutCallCount);
    }

    [Fact]
    public async Task Logout_WhenStampUpdateFails_ReturnsGenericServerError()
    {
        var service = new FakeAuthService(LogoutResult.StampUpdateFailed);
        var controller = CreateController(UserId.ToString(), service);

        var result = await controller.Logout(CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(objectResult.Value));
        Assert.Equal(
            "Sign-out could not revoke the session. Please try again.",
            payload.RootElement.GetProperty("message").GetString());
        Assert.Equal(1, service.LogoutCallCount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    public async Task Logout_WhenSessionHasNoValidUserId_ReturnsUnauthorizedWithoutCallingService(
        string? nameIdentifier)
    {
        var service = new FakeAuthService(LogoutResult.Succeeded);
        var controller = CreateController(nameIdentifier, service);

        var result = await controller.Logout(CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
        Assert.Equal(0, service.LogoutCallCount);
    }

    private static AuthController CreateController(string? nameIdentifier, IAuthService service)
    {
        Claim[] claims = nameIdentifier is null
            ? []
            : [new Claim(ClaimTypes.NameIdentifier, nameIdentifier)];
        var identity = new ClaimsIdentity(claims, authenticationType: "Test");

        return new AuthController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                }
            }
        };
    }

    private sealed class FakeAuthService(LogoutResult logoutResult) : IAuthService
    {
        public int LogoutCallCount { get; private set; }
        public Guid? LastUserId { get; private set; }

        public Task<CurrentUserDto?> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<LogoutResult> LogoutAsync(Guid userId, CancellationToken ct = default)
        {
            LogoutCallCount++;
            LastUserId = userId;
            return Task.FromResult(logoutResult);
        }

        public Task<CurrentUserDto?> GetCurrentUserAsync(Guid userId, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
