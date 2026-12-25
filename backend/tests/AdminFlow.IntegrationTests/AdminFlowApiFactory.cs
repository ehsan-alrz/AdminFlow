using AdminFlow.Domain.Auditing;
using AdminFlow.Domain.Departments;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdminFlow.IntegrationTests;

/// <summary>
/// Boots the real API pipeline with the SQL Server context swapped for a private
/// EF InMemory database and the production role/admin seeders applied.
/// Each factory instance owns its own database so tests never share state.
/// </summary>
public sealed class AdminFlowApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@integration.test";
    public const string AdminPassword = "AdminPassw0rd!";
    public const string AdminFullName = "Integration Administrator";
    public const string DefaultUserPassword = "UserPassw0rd!";

    private readonly string _databaseName = $"AdminFlowIntegration-{Guid.NewGuid():N}";
    private readonly InMemoryDatabaseRoot _root = new();
    private readonly Action<IServiceCollection>? _configureServices;

    public AdminFlowApiFactory(Action<IServiceCollection>? configureServices = null)
    {
        _configureServices = configureServices;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting(
            "ConnectionStrings:DefaultConnection",
            "Server=unused;Database=AdminFlowIntegration;Trusted_Connection=True;");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName, _root));

            _configureServices?.Invoke(services);
        });
    }

    /// <summary>Starts the host and runs the production seeders against the test database.</summary>
    public async Task<AdminFlowApiFactory> SeedAsync()
    {
        using var scope = Services.CreateScope();
        await RoleSeeder.SeedRolesAsync(scope.ServiceProvider);
        await AdminSeeder.SeedAdminAsync(
            scope.ServiceProvider, AdminEmail, AdminPassword, AdminFullName);
        return this;
    }

    /// <summary>
    /// The auth cookie is marked Secure, so requests run against an HTTPS base address.
    /// </summary>
    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    public async Task<HttpClient> LoginAsync(string email, string password)
    {
        var client = CreateHttpsClient();
        using var response = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password });
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    public Task<HttpClient> LoginAsAdminAsync() => LoginAsync(AdminEmail, AdminPassword);

    /// <summary>Logs in and returns the issued auth cookie for replay assertions.</summary>
    public async Task<(HttpClient Client, string Cookie)> LoginWithCookieAsync(
        string email, string password)
    {
        var client = CreateHttpsClient();
        using var response = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password });
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);

        var cookie = response.Headers
            .GetValues("Set-Cookie")
            .Single(value => value.StartsWith("adminflow.auth=", StringComparison.Ordinal))
            .Split(';')[0];

        return (client, cookie);
    }

    /// <summary>
    /// Sends a fixed <c>Cookie</c> header replaying a captured auth cookie; the client
    /// starts with an empty cookie container.
    /// </summary>
    public HttpClient CreateHttpsClientWithCookie(string cookie)
    {
        var client = CreateHttpsClient();
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        return client;
    }

    public async Task<HttpClient> CreateClientAsAsync(string role, Guid? departmentId = null)
    {
        var (_, email, password) = await CreateUserAsync(role, departmentId);
        return await LoginAsync(email, password);
    }

    public async Task<(Guid Id, string Email, string Password)> CreateUserAsync(
        string? role,
        Guid? departmentId = null,
        string? email = null,
        string? password = null)
    {
        var rolePrefix = role?.ToLowerInvariant() ?? "roleless";
        var userEmail = email ?? $"{rolePrefix}-{Guid.NewGuid():N}@integration.test";
        var userPassword = password ?? DefaultUserPassword;

        using var scope = Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = userEmail,
            Email = userEmail,
            EmailConfirmed = true,
            FullName = $"{role ?? "Roleless"} User",
            IsActive = true,
            DepartmentId = departmentId
        };

        var created = await userManager.CreateAsync(user, userPassword);
        Assert.True(
            created.Succeeded,
            string.Join("; ", created.Errors.Select(error => error.Description)));

        if (role is not null)
        {
            var roleAssigned = await userManager.AddToRoleAsync(user, role);
            Assert.True(
                roleAssigned.Succeeded,
                string.Join("; ", roleAssigned.Errors.Select(error => error.Description)));
        }

        return (user.Id, userEmail, userPassword);
    }

    public async Task<Guid> GetUserIdAsync(string email)
    {
        using var scope = Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);
        Assert.NotNull(user);
        return user!.Id;
    }

    public async Task<Guid> SeedDepartmentAsync(string name = "Operations", string code = "OPS")
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var department = Department.Create(name, code);
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        return department.Id;
    }

    public async Task SeedAuditEntriesAsync(params AuditEntry[] entries)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AuditEntries.AddRange(entries);
        await db.SaveChangesAsync();
    }

    public async Task<Guid> SeedTransactionAsync(
        Guid createdByUserId,
        Guid? departmentId = null,
        string subject = "Seeded transaction")
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var transaction = Domain.Transactions.Transaction.Create(
            subject, "Seeded through the test factory.", createdByUserId, departmentId);
        db.Transactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }

    /// <summary>
    /// Seeds a completed row the way a pre-Task #15 database looks after the
    /// migration: no pending step and no review-history records.
    /// </summary>
    public async Task<Guid> SeedCompletedTransactionAsync(
        Guid createdByUserId,
        Guid? departmentId = null,
        bool rejected = false,
        string subject = "Seeded completed transaction")
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var transaction = Domain.Transactions.Transaction.Create(
            subject, "Seeded through the test factory.", createdByUserId, departmentId);

        if (rejected)
        {
            transaction.Reject(Guid.NewGuid());
        }
        else
        {
            if (departmentId is not null)
            {
                transaction.Approve(Guid.NewGuid());
            }

            transaction.Approve(Guid.NewGuid());
        }

        db.Transactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }
}
