using AuthenticationService.Infrastructure.Identity;
using AuthenticationService.Infrastructure.Options;
using AuthenticationService.Infrastructure.Services;
using AuthenticationService.Infrastructure.Startup;
using AuthenticationService.UnitTests.Support;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AuthenticationService.UnitTests.Services;

public class DemoAccountTests
{
    private const string DemoEmail = "demo@example.com";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;

    public DemoAccountTests()
    {
        _userManager = IdentityTestFactory.CreateUserManagerWithRoles(out _roleManager);
    }

    private async Task<ApplicationUser> RegisterAsync(string email, params string[] roles)
    {
        var user = new ApplicationUser { UserName = email, Email = email };
        Assert.True((await _userManager.CreateAsync(user)).Succeeded);
        foreach (var role in roles)
        {
            if (!await _roleManager.RoleExistsAsync(role))
            {
                await _roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }
            await _userManager.AddToRoleAsync(user, role);
        }
        return user;
    }

    private DemoAccountResolver Resolver(string email) =>
        new(_userManager, Options.Create(new DemoOptions { Email = email }));

    private async Task RunSeederAsync(string email)
    {
        var services = new ServiceCollection()
            .AddSingleton(_userManager)
            .AddSingleton(_roleManager)
            .BuildServiceProvider();
        var seeder = new DemoUserSeeder(
            services, Options.Create(new DemoOptions { Email = email }), NullLogger<DemoUserSeeder>.Instance);

        await seeder.StartAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Resolver_NoEmailConfigured_ReturnsNull()
    {
        await RegisterAsync(DemoEmail, DemoOptions.RoleName);

        Assert.Null(await Resolver("").FindAsync());
    }

    [Fact]
    public async Task Resolver_AccountWithoutDemoRole_ReturnsNull()
    {
        // Without the role the issued token would be writable.
        await RegisterAsync(DemoEmail);

        Assert.Null(await Resolver(DemoEmail).FindAsync());
    }

    [Fact]
    public async Task Resolver_DemoAccountThatIsAlsoAdmin_ReturnsNull()
    {
        await RegisterAsync(DemoEmail, DemoOptions.RoleName, AdminOptions.RoleName);

        Assert.Null(await Resolver(DemoEmail).FindAsync());
    }

    [Fact]
    public async Task Resolver_DemoAccount_ReturnsIt()
    {
        var user = await RegisterAsync(DemoEmail, DemoOptions.RoleName);

        var found = await Resolver(DemoEmail).FindAsync();

        Assert.Equal(user.Id, found?.Id);
    }

    [Fact]
    public async Task Seeder_RegisteredAccount_GetsDemoRole()
    {
        var user = await RegisterAsync(DemoEmail);

        await RunSeederAsync(DemoEmail);

        Assert.True(await _userManager.IsInRoleAsync(user, DemoOptions.RoleName));
    }

    [Fact]
    public async Task Seeder_UnregisteredEmail_CreatesNoAccount()
    {
        await RunSeederAsync(DemoEmail);

        Assert.Null(await _userManager.FindByEmailAsync(DemoEmail));
    }

    [Fact]
    public async Task Seeder_AdminAccount_IsNotMadeTheDemoAccount()
    {
        var admin = await RegisterAsync(DemoEmail, AdminOptions.RoleName);

        await RunSeederAsync(DemoEmail);

        Assert.False(await _userManager.IsInRoleAsync(admin, DemoOptions.RoleName));
    }
}
