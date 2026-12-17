using System.Security.Claims;
using AdminFlow.Application.Auth;
using AdminFlow.Domain.Authorization;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Exercises <see cref="AuthService"/> over the real Identity managers so deactivation,
/// reactivation and the current-user lookup are proven against Microsoft's user store.
/// </summary>
public sealed class AuthServiceTests : IAsyncLifetime
{
    private const string Password = "Passw0rd!";

    private readonly RecordingAuthenticationService _authentication = new();
    private readonly FixedHttpContextAccessor _httpContextAccessor = new();
    private ServiceProvider _provider = null!;
    private AppDbContext _context = null!;
    private UserManager<ApplicationUser> _userManager = null!;
    private RoleManager<ApplicationRole> _roleManager = null!;
    private AuthService _authService = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase($"auth-{Guid.NewGuid()}"));
        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme);
        services.AddSingleton<IAuthenticationService>(_authentication);
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();
        services.AddSingleton<IHttpContextAccessor>(_httpContextAccessor);

        _provider = services.BuildServiceProvider();
        _context = _provider.GetRequiredService<AppDbContext>();
        _userManager = _provider.GetRequiredService<UserManager<ApplicationUser>>();
        _roleManager = _provider.GetRequiredService<RoleManager<ApplicationRole>>();
        _httpContextAccessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = _provider
        };
        _authService = new AuthService(
            _userManager, _provider.GetRequiredService<SignInManager<ApplicationUser>>());

        foreach (var role in Roles.All)
        {
            await _roleManager.CreateAsync(new ApplicationRole { Name = role });
        }
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task LoginAsync_WhenUserIsDeactivated_ReturnsNullAndDoesNotSignIn()
    {
        var user = await CreateUserAsync("ada@example.com", "Ada Lovelace", Roles.Employee);
        await SetActiveAsync(user, isActive: false);

        var result = await _authService.LoginAsync(new LoginRequest("ada@example.com", Password));

        Assert.Null(result);
        Assert.Equal(0, _authentication.SignInCount);
    }

    [Fact]
    public async Task LoginAsync_AfterReactivation_SignsInWithRoleAndPermissions()
    {
        var user = await CreateUserAsync("ada@example.com", "Ada Lovelace", Roles.Employee);
        await SetActiveAsync(user, isActive: false);
        Assert.Null(await _authService.LoginAsync(new LoginRequest("ada@example.com", Password)));

        await SetActiveAsync(user, isActive: true);

        var result = await _authService.LoginAsync(new LoginRequest("ada@example.com", Password));

        Assert.NotNull(result);
        Assert.Equal(user.Id, result!.Id);
        Assert.Equal("ada@example.com", result.Email);
        Assert.Equal("Ada Lovelace", result.FullName);
        Assert.Equal([Roles.Employee], result.Roles);
        Assert.Contains(Permissions.TransactionsRead, result.Permissions);
        Assert.Contains(Permissions.TransactionsCreate, result.Permissions);
        Assert.DoesNotContain(Permissions.UsersManage, result.Permissions);
        Assert.Equal(1, _authentication.SignInCount);
    }

    [Fact]
    public async Task GetCurrentUserAsync_WhenUserIsDeactivated_ReturnsNull()
    {
        var user = await CreateUserAsync("ada@example.com", "Ada Lovelace", Roles.Employee);
        await SetActiveAsync(user, isActive: false);

        var result = await _authService.GetCurrentUserAsync(user.Id);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetCurrentUserAsync_WhenUserIsActive_ReturnsTheCurrentUser()
    {
        var user = await CreateUserAsync("ada@example.com", "Ada Lovelace", Roles.Auditor);

        var result = await _authService.GetCurrentUserAsync(user.Id);

        Assert.NotNull(result);
        Assert.Equal(user.Id, result!.Id);
        Assert.Equal([Roles.Auditor], result.Roles);
    }

    private async Task<ApplicationUser> CreateUserAsync(string email, string fullName, string role)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = fullName,
            IsActive = true
        };

        var created = await _userManager.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        var roleAssigned = await _userManager.AddToRoleAsync(user, role);
        Assert.True(
            roleAssigned.Succeeded,
            string.Join("; ", roleAssigned.Errors.Select(e => e.Description)));

        return user;
    }

    private async Task SetActiveAsync(ApplicationUser user, bool isActive)
    {
        user.IsActive = isActive;
        var result = await _userManager.UpdateAsync(user);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    private sealed class FixedHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }

    private sealed class RecordingAuthenticationService : IAuthenticationService
    {
        public int SignInCount { get; private set; }

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(AuthenticateResult.NoResult());

        public Task ChallengeAsync(
            HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task ForbidAsync(
            HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task SignInAsync(
            HttpContext context,
            string? scheme,
            ClaimsPrincipal principal,
            AuthenticationProperties? properties)
        {
            SignInCount++;
            return Task.CompletedTask;
        }

        public Task SignOutAsync(
            HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;
    }
}
