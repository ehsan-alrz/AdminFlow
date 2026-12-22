using System.Net;
using System.Text.Json;
using AdminFlow.Application.Auth;
using AdminFlow.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdminFlow.IntegrationTests;

public sealed class LogoutIntegrationTests
{
    [Fact]
    public async Task Logout_rotates_the_security_stamp_and_rejects_replayed_cookies()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();

        var (firstClient, firstCookie) = await app.LoginWithCookieAsync(
            AdminFlowApiFactory.AdminEmail, AdminFlowApiFactory.AdminPassword);
        using var first = firstClient;
        var (secondClient, _) = await app.LoginWithCookieAsync(
            AdminFlowApiFactory.AdminEmail, AdminFlowApiFactory.AdminPassword);
        using var second = secondClient;

        using var loggedOut = await first.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);
        AssertAuthCookieCleared(loggedOut);

        using var firstMe = await first.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, firstMe.StatusCode);

        using var replayClient = app.CreateHttpsClientWithCookie(firstCookie);
        using var replayedMe = await replayClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, replayedMe.StatusCode);

        using var replayedProtected = await replayClient.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Unauthorized, replayedProtected.StatusCode);

        // Identity's security stamp is per user, so the other live session dies too.
        using var secondMe = await second.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, secondMe.StatusCode);

        using var fresh = await app.LoginAsAdminAsync();
        using var freshMe = await fresh.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, freshMe.StatusCode);
    }

    [Fact]
    public async Task Logout_WhenStampUpdateFails_Returns500AndKeepsTheSessionAlive()
    {
        using var app = new AdminFlowApiFactory(services =>
        {
            services.RemoveAll<IAuthService>();
            services.AddScoped<AuthService>();
            services.AddScoped<IAuthService>(provider =>
                new StampFailingAuthService(provider.GetRequiredService<AuthService>()));
        });
        await app.SeedAsync();

        var (client, cookie) = await app.LoginWithCookieAsync(
            AdminFlowApiFactory.AdminEmail, AdminFlowApiFactory.AdminPassword);

        using var logout = await client.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.InternalServerError, logout.StatusCode);
        var payload = await logout.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            "Sign-out could not revoke the session. Please try again.",
            payload.GetProperty("message").GetString());
        var setCookies = logout.Headers.TryGetValues("Set-Cookie", out var values)
            ? values
            : [];
        Assert.DoesNotContain(
            setCookies,
            value => value.StartsWith("adminflow.auth=", StringComparison.Ordinal));

        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        using var replayClient = app.CreateHttpsClientWithCookie(cookie);
        using var replayedMe = await replayClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, replayedMe.StatusCode);
    }

    [Fact]
    public async Task Anonymous_logout_is_rejected()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var client = app.CreateHttpsClient();

        using var response = await client.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static void AssertAuthCookieCleared(HttpResponseMessage response)
    {
        var setCookies = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values
            : [];
        var deletion = Assert.Single(
            setCookies,
            cookie => cookie.StartsWith("adminflow.auth=", StringComparison.Ordinal));

        Assert.Equal("adminflow.auth=", deletion.Split(';', 2)[0]);
        var lower = deletion.ToLowerInvariant();
        Assert.True(
            lower.Contains("expires=thu, 01 jan 1970", StringComparison.Ordinal) ||
            lower.Contains("max-age=0", StringComparison.Ordinal),
            $"Expected an expired auth cookie deletion, got: {deletion}");
    }

    private sealed class StampFailingAuthService(IAuthService inner) : IAuthService
    {
        public Task<CurrentUserDto?> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
            inner.LoginAsync(request, ct);

        public Task<LogoutResult> LogoutAsync(Guid userId, CancellationToken ct = default) =>
            Task.FromResult(LogoutResult.StampUpdateFailed);

        public Task<CurrentUserDto?> GetCurrentUserAsync(
            Guid userId, CancellationToken ct = default) =>
            inner.GetCurrentUserAsync(userId, ct);
    }
}
