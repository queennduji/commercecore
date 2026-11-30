using AuthenticationService.Infrastructure.Identity;
using AuthenticationService.Infrastructure.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AuthenticationService.Infrastructure.Startup;

/// <summary>Runs once at startup and marks the configured Demo:Email account as read-only by
/// giving it the "Demo" role.
///
/// It deliberately never creates the account. The demo needs real order history, which has to be
/// created through the normal API while the account can still write (see deploy/seed_demo.py), so
/// the order is: register and seed first, then set Demo:Email and restart.
///
/// An admin account is never turned into the demo account - that would hand every anonymous
/// visitor an Admin token.</summary>
public class DemoUserSeeder : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly DemoOptions _options;
    private readonly ILogger<DemoUserSeeder> _logger;

    public DemoUserSeeder(IServiceProvider serviceProvider, IOptions<DemoOptions> options, ILogger<DemoUserSeeder> logger)
    {
        _serviceProvider = serviceProvider;
        _options = options.Value;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Email))
        {
            return;
        }

        using var scope = _serviceProvider.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync(DemoOptions.RoleName))
        {
            await roleManager.CreateAsync(new IdentityRole<Guid>(DemoOptions.RoleName));
        }

        var user = await userManager.FindByEmailAsync(_options.Email);
        if (user is null)
        {
            _logger.LogWarning("Demo:Email is set but no such account is registered - demo mode stays off.");
            return;
        }

        if (await userManager.IsInRoleAsync(user, AdminOptions.RoleName))
        {
            _logger.LogError("Demo:Email points at an Admin account - refusing to use it as the demo account.");
            return;
        }

        if (!await userManager.IsInRoleAsync(user, DemoOptions.RoleName))
        {
            await userManager.AddToRoleAsync(user, DemoOptions.RoleName);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
