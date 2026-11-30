using MediatR;

namespace AuthenticationService.Application.Queries;

/// <summary>Whether POST /api/auth/demo would succeed right now - lets Storefront hide the demo
/// button instead of offering one that fails.</summary>
public record DemoStatusQuery : IRequest<bool>;
