namespace ApiGateway.Api.Options;

public class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public int PermitLimit { get; set; } = 100;

    /// <summary>Separate budget for public catalog reads - see RateLimiting.CatalogReads.</summary>
    public int CatalogReadPermitLimit { get; set; } = 1200;

    public int WindowSeconds { get; set; } = 60;
}
