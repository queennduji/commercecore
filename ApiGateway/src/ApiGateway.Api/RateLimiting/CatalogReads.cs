namespace ApiGateway.Api.RateLimiting;

/// <summary>The public, read-only catalog requests, which get their own larger rate-limit budget.
///
/// Storefront renders catalog pages on its host's servers, so every visitor's browsing arrives here
/// from the same few addresses, and one page asks for stock once per product. Under the general
/// per-address limit, ordinary browsing by a handful of people was enough to start failing pages.
///
/// Deliberately narrow: only safe methods, and only data anyone may read. Sign-in, carts, orders
/// and every write stay on the general budget, which is the one that slows down abuse.</summary>
public static class CatalogReads
{
    private static readonly PathString[] Paths = ["/api/products", "/api/categories", "/api/inventory"];

    // Lives under /api/inventory but is part of checkout, not browsing.
    private static readonly PathString Reservations = new("/api/inventory/reservations");

    public static bool Matches(HttpRequest request) =>
        (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        && Paths.Any(path => request.Path.StartsWithSegments(path))
        && !request.Path.StartsWithSegments(Reservations);
}
