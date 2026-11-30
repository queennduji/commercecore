namespace ApiGateway.Api.Options;

/// <summary>Networks (CIDR) a reverse proxy in front of this gateway connects from. Only a
/// connection from one of these has its X-Forwarded-For header believed. Empty means there is no
/// proxy and the connecting address is the client - the right default, since trusting the header
/// from anyone would let a caller pick a fresh rate-limit bucket per request.</summary>
public class TrustedProxyOptions
{
    public const string SectionName = "TrustedProxies";

    public string[] Networks { get; set; } = [];
}
