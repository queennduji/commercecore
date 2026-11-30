using AuthenticationService.Infrastructure.Identity;
using AuthenticationService.Infrastructure.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace AuthenticationService.Infrastructure.Services;

/// <summary>The one definition of "this account is safe to hand to an anonymous visitor", shared
/// by the demo login and the status check so they can't disagree.</summary>
public class DemoAccountResolver
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly DemoOptions _options;

    public DemoAccountResolver(UserManager<ApplicationUser> userManager, IOptions<DemoOptions> options)
    {
        _userManager = userManager;
        _options = options.Value;
    }

    public async Task<ApplicationUser?> FindAsync()
    {
        if (string.IsNullOrWhiteSpace(_options.Email))
        {
            return null;
        }

        var user = await _userManager.FindByEmailAsync(_options.Email);
        if (user is null)
        {
            return null;
        }

        // Both checks matter: without the Demo role the token would be writable, and an Admin
        // role on the same account must close the door.
        var roles = await _userManager.GetRolesAsync(user);
        return roles.Contains(DemoOptions.RoleName) && !roles.Contains(AdminOptions.RoleName) ? user : null;
    }
}
