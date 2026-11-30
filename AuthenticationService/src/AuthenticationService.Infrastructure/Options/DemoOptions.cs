namespace AuthenticationService.Infrastructure.Options;

/// <summary>The public read-only demo account. Setting Demo:Email is the one switch that turns
/// demo mode on: DemoUserSeeder gives that account the "Demo" role at startup, POST
/// /api/auth/demo signs visitors into it without a password, and ApiGateway rejects every write
/// made with a token carrying the role. Empty (the default) means no demo mode at all.</summary>
public class DemoOptions
{
    public const string SectionName = "Demo";
    public const string RoleName = "Demo";

    public string Email { get; set; } = string.Empty;
}
