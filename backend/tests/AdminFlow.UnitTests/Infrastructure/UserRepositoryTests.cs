using AdminFlow.Application.Users;
using AdminFlow.Domain.Authorization;
using AdminFlow.Domain.Departments;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AdminFlow.UnitTests.Infrastructure;

/// <summary>
/// Exercises the real <see cref="UserRepository"/> over an Identity EF store, so email
/// normalization, role mapping and the delete-on-role-failure rollback are proven against
/// Microsoft's user store rather than a hand-written fake.
/// </summary>
public sealed class UserRepositoryTests : IAsyncLifetime
{
    private ServiceProvider _provider = null!;
    private AppDbContext _context = null!;
    private UserManager<ApplicationUser> _userManager = null!;
    private RoleManager<ApplicationRole> _roleManager = null!;
    private UserRepository _repository = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase($"users-{Guid.NewGuid()}"));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>();

        _provider = services.BuildServiceProvider();
        _context = _provider.GetRequiredService<AppDbContext>();
        _userManager = _provider.GetRequiredService<UserManager<ApplicationUser>>();
        _roleManager = _provider.GetRequiredService<RoleManager<ApplicationRole>>();
        _repository = new UserRepository(_userManager);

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
    public async Task ListAsync_ReturnsTheRoleAndDepartmentName()
    {
        var department = await AddDepartmentAsync("Finance", "FIN");
        var user = await CreateUserAsync(
            "ada@example.com", "Ada Lovelace", Roles.Employee, department.Id);

        var users = await _repository.ListAsync();

        var summary = Assert.Single(users);
        Assert.Equal(user.Id, summary.Id);
        Assert.Equal("ada@example.com", summary.Email);
        Assert.Equal("Ada Lovelace", summary.FullName);
        Assert.Equal(Roles.Employee, summary.Role);
        Assert.Equal(department.Id, summary.DepartmentId);
        Assert.Equal("Finance", summary.DepartmentName);
    }

    [Fact]
    public async Task EmailExistsAsync_IgnoresCase()
    {
        await CreateUserAsync("ada@example.com", "Ada Lovelace", Roles.Auditor, null);

        Assert.True(await _repository.EmailExistsAsync("ADA@EXAMPLE.COM"));
        Assert.False(await _repository.EmailExistsAsync("grace@example.com"));
    }

    [Fact]
    public async Task CreateAsync_PersistsTheUserWithTheRequestedRole()
    {
        var department = await AddDepartmentAsync("Finance", "FIN");

        var outcome = await _repository.CreateAsync(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Employee, department.Id);

        Assert.True(outcome.Succeeded);
        var user = await _userManager.FindByIdAsync(outcome.Id.ToString());
        Assert.NotNull(user);
        Assert.Equal("Ada Lovelace", user!.FullName);
        Assert.Equal(department.Id, user.DepartmentId);
        Assert.Equal([Roles.Employee], await _userManager.GetRolesAsync(user));
    }

    [Fact]
    public async Task CreateAsync_WithDuplicateEmail_ReturnsConflictAndKeepsOneAccount()
    {
        var first = await _repository.CreateAsync(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", Roles.Auditor, null);
        Assert.True(first.Succeeded);

        var second = await _repository.CreateAsync(
            "ADA@example.com", "Ada Again", "Passw0rd!", Roles.Auditor, null);

        Assert.False(second.Succeeded);
        Assert.True(second.IsConflict);
        Assert.Equal(1, await _context.Users.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_WhenRoleDoesNotExist_RollsTheAccountBack()
    {
        var outcome = await _repository.CreateAsync(
            "ada@example.com", "Ada Lovelace", "Passw0rd!", "Wizard", null);

        Assert.False(outcome.Succeeded);
        Assert.Null(await _userManager.FindByEmailAsync("ada@example.com"));
        Assert.Equal(0, await _context.Users.CountAsync());
    }

    [Fact]
    public async Task FindAsync_ReturnsTheSummaryWithRoleDepartmentAndStatus()
    {
        var department = await AddDepartmentAsync("Finance", "FIN");
        var user = await CreateUserAsync(
            "ada@example.com", "Ada Lovelace", Roles.Employee, department.Id);

        var summary = await _repository.FindAsync(user.Id);

        Assert.NotNull(summary);
        Assert.Equal(user.Id, summary!.Id);
        Assert.Equal("ada@example.com", summary.Email);
        Assert.Equal("Ada Lovelace", summary.FullName);
        Assert.Equal(Roles.Employee, summary.Role);
        Assert.Equal(department.Id, summary.DepartmentId);
        Assert.Equal("Finance", summary.DepartmentName);
        Assert.True(summary.IsActive);
    }

    [Fact]
    public async Task FindAsync_WhenUserDoesNotExist_ReturnsNull()
    {
        Assert.Null(await _repository.FindAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task UpdateAsync_ReplacesTheFullNameRoleAndDepartment()
    {
        var oldDepartment = await AddDepartmentAsync("Support", "SUP");
        var newDepartment = await AddDepartmentAsync("Finance", "FIN");
        var user = await CreateUserAsync(
            "ada@example.com", "Ada Lovelace", Roles.Employee, oldDepartment.Id);
        var oldSecurityStamp = await _userManager.GetSecurityStampAsync(user);

        var outcome = await _repository.UpdateAsync(
            user.Id, "Grace Hopper", Roles.DepartmentManager, newDepartment.Id);

        Assert.True(outcome.Succeeded);
        var updated = await _userManager.FindByIdAsync(user.Id.ToString());
        Assert.NotNull(updated);
        Assert.Equal("Grace Hopper", updated!.FullName);
        Assert.Equal(newDepartment.Id, updated.DepartmentId);
        Assert.Equal([Roles.DepartmentManager], await _userManager.GetRolesAsync(updated));
        Assert.NotEqual(oldSecurityStamp, await _userManager.GetSecurityStampAsync(updated));

        var summary = await _repository.FindAsync(user.Id);
        Assert.NotNull(summary);
        Assert.Equal("Grace Hopper", summary!.FullName);
        Assert.Equal(Roles.DepartmentManager, summary.Role);
        Assert.Equal("Finance", summary.DepartmentName);
    }

    [Fact]
    public async Task UpdateAsync_NormalizesMultipleRolesToTheRequestedRole()
    {
        var user = await CreateUserAsync(
            "ada@example.com", "Ada Lovelace", Roles.Employee, departmentId: null);
        await _userManager.AddToRoleAsync(user, Roles.Auditor);

        var outcome = await _repository.UpdateAsync(
            user.Id, "Ada Lovelace", Roles.DepartmentManager, departmentId: null);

        Assert.True(outcome.Succeeded);
        var updated = await _userManager.FindByIdAsync(user.Id.ToString());
        Assert.Equal([Roles.DepartmentManager], await _userManager.GetRolesAsync(updated!));
    }

    [Fact]
    public async Task UpdateAsync_WhenTheUserDoesNotExist_ReturnsNotFound()
    {
        var outcome = await _repository.UpdateAsync(
            Guid.NewGuid(), "Grace Hopper", Roles.Auditor, departmentId: null);

        Assert.False(outcome.Succeeded);
        Assert.True(outcome.NotFound);
    }

    [Fact]
    public async Task UpdateAsync_WhenTheRoleWriteFails_StillRotatesTheSecurityStamp()
    {
        var user = await CreateUserAsync(
            "ada@example.com", "Ada Lovelace", Roles.Employee, departmentId: null);
        var oldSecurityStamp = await _userManager.GetSecurityStampAsync(user);

        var outcome = await _repository.UpdateAsync(
            user.Id, "Grace Hopper", "Wizard", departmentId: null);

        Assert.False(outcome.Succeeded);
        var unchanged = await _userManager.FindByIdAsync(user.Id.ToString());
        Assert.NotNull(unchanged);
        Assert.NotEqual(oldSecurityStamp, await _userManager.GetSecurityStampAsync(unchanged!));
        Assert.Equal("Ada Lovelace", unchanged!.FullName);
        Assert.Equal([Roles.Employee], await _userManager.GetRolesAsync(unchanged));
    }

    [Fact]
    public async Task SetActiveAsync_TogglesIsActiveAndRotatesTheSecurityStamp()
    {
        var user = await CreateUserAsync(
            "ada@example.com", "Ada Lovelace", Roles.Auditor, departmentId: null);
        var initialStamp = await _userManager.GetSecurityStampAsync(user);

        var deactivated = await _repository.SetActiveAsync(user.Id, isActive: false);

        Assert.True(deactivated.Succeeded);
        var inactive = await _repository.FindAsync(user.Id);
        Assert.NotNull(inactive);
        Assert.False(inactive!.IsActive);
        var inactiveUser = await _userManager.FindByIdAsync(user.Id.ToString());
        Assert.False(inactiveUser!.IsActive);
        var inactiveStamp = await _userManager.GetSecurityStampAsync(inactiveUser);
        Assert.NotEqual(initialStamp, inactiveStamp);

        var reactivated = await _repository.SetActiveAsync(user.Id, isActive: true);

        Assert.True(reactivated.Succeeded);
        Assert.True((await _repository.FindAsync(user.Id))!.IsActive);
        var activeUser = await _userManager.FindByIdAsync(user.Id.ToString());
        Assert.True(activeUser!.IsActive);
        Assert.NotEqual(inactiveStamp, await _userManager.GetSecurityStampAsync(activeUser));
    }

    [Fact]
    public async Task SetActiveAsync_WhenTheUserDoesNotExist_ReturnsNotFound()
    {
        var outcome = await _repository.SetActiveAsync(Guid.NewGuid(), isActive: false);

        Assert.False(outcome.Succeeded);
        Assert.True(outcome.NotFound);
    }

    private async Task<Department> AddDepartmentAsync(string name, string code)
    {
        var department = Department.Create(name, code);
        _context.Departments.Add(department);
        await _context.SaveChangesAsync();
        return department;
    }

    private async Task<ApplicationUser> CreateUserAsync(
        string email, string fullName, string role, Guid? departmentId)
    {
        var outcome = await _repository.CreateAsync(
            email, fullName, "Passw0rd!", role, departmentId);
        Assert.True(outcome.Succeeded);

        var user = await _userManager.FindByIdAsync(outcome.Id.ToString());
        Assert.NotNull(user);
        return user!;
    }
}
