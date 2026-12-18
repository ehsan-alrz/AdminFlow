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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Exercises <see cref="AuthService"/> over the real Identity managers so deactivation,
/// reactivation, the current-user lookup and logout stamp rotation are proven against
/// Microsoft's user store.
/// </summary>
public sealed class AuthServiceTests : IAsyncLifetime
{
    private const string Password = "Passw0rd!";

    private readonly List<string> _events = [];
    private readonly RecordingAuthenticationService _authentication = new();
    private readonly FixedHttpContextAccessor _httpContextAccessor = new();
    private ServiceProvider _provider = null!;
    private AppDbContext _context = null!;
    private RecordingUserManager _userManager = null!;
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
        _userManager = new RecordingUserManager(
            _provider.GetRequiredService<IUserStore<ApplicationUser>>(),
            _provider.GetRequiredService<IOptions<IdentityOptions>>(),
            _provider.GetRequiredService<IPasswordHasher<ApplicationUser>>(),
            _provider.GetServices<IUserValidator<ApplicationUser>>(),
            _provider.GetServices<IPasswordValidator<ApplicationUser>>(),
            _provider.GetRequiredService<ILookupNormalizer>(),
            _provider.GetRequiredService<IdentityErrorDescriber>(),
            _provider,
            _provider.GetRequiredService<ILogger<UserManager<ApplicationUser>>>(),
            _events);
        _roleManager = _provider.GetRequiredService<RoleManager<ApplicationRole>>();
        _httpContextAccessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = _provider
        };
        _authentication.Events = _events;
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

    [Fact]
    public async Task LogoutAsync_WhenUserExists_RotatesStampBeforeSigningOut()
    {
        var user = await CreateUserAsync("ada@example.com", "Ada Lovelace", Roles.Employee);
        var originalStamp = user.SecurityStamp;

        var result = await _authService.LogoutAsync(user.Id);

        Assert.Equal(LogoutResult.Succeeded, result);
        Assert.NotEqual(originalStamp, user.SecurityStamp);
        Assert.Equal(1, _authentication.SignOutCount);
        Assert.Equal(["stamp", "signout"], _events);
    }

    [Fact]
    public async Task LogoutAsync_WhenUserIsMissing_ReturnsUserNotFoundWithoutSigningOut()
    {
        var result = await _authService.LogoutAsync(Guid.NewGuid());

        Assert.Equal(LogoutResult.UserNotFound, result);
        Assert.Equal(0, _authentication.SignOutCount);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task LogoutAsync_WhenUserIsDeactivated_ReturnsUserNotFoundWithoutSigningOut()
    {
        var user = await CreateUserAsync("ada@example.com", "Ada Lovelace", Roles.Employee);
        await SetActiveAsync(user, isActive: false);

        var result = await _authService.LogoutAsync(user.Id);

        Assert.Equal(LogoutResult.UserNotFound, result);
        Assert.Equal(0, _authentication.SignOutCount);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task LogoutAsync_WhenStampUpdateFails_ReturnsStampUpdateFailedWithoutSigningOut()
    {
        var user = await CreateUserAsync("ada@example.com", "Ada Lovelace", Roles.Employee);
        var originalStamp = user.SecurityStamp;
        _userManager.FailStampUpdate = true;

        var result = await _authService.LogoutAsync(user.Id);

        Assert.Equal(LogoutResult.StampUpdateFailed, result);
        Assert.Equal(originalStamp, user.SecurityStamp);
        Assert.Equal(0, _authentication.SignOutCount);
        Assert.Equal(["stamp"], _events);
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

    private sealed class RecordingUserManager : UserManager<ApplicationUser>
    {
        private readonly List<string> _events;

        public RecordingUserManager(
            IUserStore<ApplicationUser> store,
            IOptions<IdentityOptions> optionsAccessor,
            IPasswordHasher<ApplicationUser> passwordHasher,
            IEnumerable<IUserValidator<ApplicationUser>> userValidators,
            IEnumerable<IPasswordValidator<ApplicationUser>> passwordValidators,
            ILookupNormalizer keyNormalizer,
            IdentityErrorDescriber errors,
            IServiceProvider services,
            ILogger<UserManager<ApplicationUser>> logger,
            List<string> events)
            : base(
                store,
                optionsAccessor,
                passwordHasher,
                userValidators,
                passwordValidators,
                keyNormalizer,
                errors,
                services,
                logger)
        {
            _events = events;
        }

        public bool FailStampUpdate { get; set; }

        public override async Task<IdentityResult> UpdateSecurityStampAsync(ApplicationUser user)
        {
            _events.Add("stamp");

            if (FailStampUpdate)
            {
                return IdentityResult.Failed(new IdentityError
                {
                    Code = "StampUpdateFailed",
                    Description = "Simulated stamp update failure."
                });
            }

            return await base.UpdateSecurityStampAsync(user);
        }
    }

    private sealed class RecordingAuthenticationService : IAuthenticationService
    {
        public int SignInCount { get; private set; }
        public int SignOutCount { get; private set; }
        public List<string>? Events { get; set; }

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
            HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            SignOutCount++;
            Events?.Add("signout");
            return Task.CompletedTask;
        }
    }
}
