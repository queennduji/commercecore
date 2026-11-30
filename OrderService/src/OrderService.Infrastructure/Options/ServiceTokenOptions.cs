namespace OrderService.Infrastructure.Options;

/// <summary>The same "Jwt" settings the API validates inbound tokens with, read here to sign the
/// ones this service issues to itself - see ServiceAuthorizationHandler.</summary>
public class ServiceTokenOptions
{
    public const string SectionName = "Jwt";

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
}
