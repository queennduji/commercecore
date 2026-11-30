using System.Threading.RateLimiting;
using ApiGateway.Api.Middleware;
using ApiGateway.Api.Options;
using ApiGateway.Api.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

var otelOptions = builder.Configuration.GetSection(OtelOptions.SectionName).Get<OtelOptions>()
    ?? throw new InvalidOperationException("Otel configuration section is missing.");

// Traces and logs deliberately go to two different backends – see OtelOptions – so this is two
// separate OTLP exporters, not one shared endpoint. Every downstream YARP proxy call also gets
// an outbound span from AddHttpClientInstrumentation() below, since YARP's forwarder runs on the
// standard .NET HttpClient machinery that instrumentation patches – a gateway->backend hop shows
// up in the trace the same as any other service's outbound HTTP call.
builder.Logging.AddOpenTelemetry(logging =>
{
    logging.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(otelOptions.ServiceName));
    logging.IncludeFormattedMessage = true;
    logging.IncludeScopes = true;
    logging.AddOtlpExporter(otlp => otlp.Endpoint = new Uri(otelOptions.LogsEndpoint));
});

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(otelOptions.ServiceName))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddOtlpExporter(otlp => otlp.Endpoint = new Uri(otelOptions.TracesEndpoint)));

builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// Storefront's cart calls (anonymous by design – browsing/guest-cart routes) go straight from
// the browser to the gateway instead of through Storefront's own server, so those origins need
// an explicit CORS allow. No credentials mode: nothing here relies on cookies crossing origins,
// only a plain Authorization header on authenticated calls, which AllowAnyHeader covers.
const string StorefrontCorsPolicy = "Storefront";
builder.Services.AddCors(options =>
{
    var corsOptions = builder.Configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>()
        ?? new CorsOptions();

    options.AddPolicy(StorefrontCorsPolicy, policy =>
    {
        if (corsOptions.AllowedOrigins.Length > 0)
        {
            policy.WithOrigins(corsOptions.AllowedOrigins).AllowAnyMethod().AllowAnyHeader();
        }
    });
});

// Behind nginx every connection comes from nginx's own address, so without this the "per client IP"
// limiter below would put every visitor in one shared bucket. Read lazily from IConfiguration for
// the same test-host-override reason as the JWT options below.
builder.Services
    .AddOptions<ForwardedHeadersOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        var networks = configuration.GetSection(TrustedProxyOptions.SectionName).Get<TrustedProxyOptions>()?.Networks ?? [];

        // The built-in defaults trust loopback; start from nothing so config is the whole story.
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var network in networks)
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }

        // Must stay None when no network is configured: with both trust lists empty the
        // middleware would accept the header from anyone.
        options.ForwardedHeaders = networks.Length > 0 ? ForwardedHeaders.XForwardedFor : ForwardedHeaders.None;
    });

// Fixed-window, per-client-IP global limit – applies to every route (including /health and
// unauthenticated requests to protected routes) since abuse doesn't stop at auth. Read lazily
// from IConfiguration for the same test-host-override reason as the JWT options below.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (context, cancellationToken) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? ((int)retryAfter.TotalSeconds).ToString()
            : "60";
        return ValueTask.CompletedTask;
    };

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        var rateLimitingOptions = httpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>() ?? new RateLimitingOptions();

        var client = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // Two independent budgets per client - see CatalogReads for why browsing has its own.
        var isCatalogRead = CatalogReads.Matches(httpContext.Request);
        var partitionKey = isCatalogRead ? $"catalog:{client}" : client;
        var permitLimit = isCatalogRead ? rateLimitingOptions.CatalogReadPermitLimit : rateLimitingOptions.PermitLimit;

        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromSeconds(rateLimitingOptions.WindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

// Resolved lazily from IConfiguration at options-creation time (not eagerly from
// builder.Configuration) so test hosts that layer config overrides via
// WebApplicationFactory.ConfigureAppConfiguration see the overridden values – same pattern
// used by every other service's JWT setup in this platform.
builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IConfiguration>((options, configuration) =>
    {
        var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
            ?? throw new InvalidOperationException("Jwt configuration section is missing.");

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(jwtOptions.Key))
        };
    });

// "RequireAuthenticatedUser" is applied per-route via the ReverseProxy:Routes config, only on
// the four fully-protected downstream services (Order/Payment/Shipping/Notification – those
// controllers are blanket [Authorize] with no anonymous actions). Auth/Catalog/Inventory/Cart
// routes carry no AuthorizationPolicy here and stay pass-through: those controllers have
// per-action [AllowAnonymous]/[Authorize] mixes (e.g. browsing products, guest carts, register/
// login), and blanket gateway enforcement there would incorrectly block requests that are
// legitimately anonymous today. Each downstream service still validates independently either
// way – this policy only decides whether the gateway itself rejects before proxying.
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("RequireAuthenticatedUser", policy => policy.RequireAuthenticatedUser());
});

var app = builder.Build();

// First, so everything after it (the rate limiter above all) sees the real client address.
app.UseForwardedHeaders();

// Ahead of auth deliberately – a client hammering a protected route with no/bad tokens should
// still get rate-limited, not exempted because every request fails auth first.
app.UseRateLimiter();

app.UseCors(StorefrontCorsPolicy);
app.UseAuthentication();
// Needs the authenticated user, so it can't run any earlier than this.
app.UseMiddleware<DemoReadOnlyMiddleware>();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.MapReverseProxy();

app.Run();

public partial class Program;
