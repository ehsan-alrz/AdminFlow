using System.Net;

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
    public async Task Anonymous_logout_is_rejected()
    {
        using var app = new AdminFlowApiFactory();
        await app.SeedAsync();
        using var client = app.CreateHttpsClient();

        using var response = await client.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
