namespace ApiGateway.Api.Middleware;

/// <summary>Makes the public demo account read-only: a token carrying the "Demo" role may only use
/// safe HTTP methods. One rule here, instead of an attribute on every write action in eight
/// services, so a new endpoint is covered the day it's added.
///
/// This relies on the gateway being the only way in, which holds for the deployed stack (no
/// backend service publishes a port). Hitting a service's own port in local dev skips it.</summary>
public class DemoReadOnlyMiddleware
{
    /// <summary>Must match AuthenticationService's DemoOptions.RoleName.</summary>
    public const string DemoRole = "Demo";

    public const string Message = "This is a read-only demo account, so changes are disabled.";

    // /api/auth acts on credentials in the request body (a password or a refresh token), never on
    // the bearer token, and a demo visitor still has to be able to refresh and sign out.
    private static readonly PathString AuthPath = new("/api/auth");

    private readonly RequestDelegate _next;

    public DemoReadOnlyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var isSafeMethod = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

        if (!isSafeMethod && context.User.IsInRole(DemoRole) && !context.Request.Path.StartsWithSegments(AuthPath))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { errors = new[] { Message } });
            return;
        }

        await _next(context);
    }
}
