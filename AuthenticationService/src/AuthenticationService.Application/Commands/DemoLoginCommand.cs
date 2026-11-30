using AuthenticationService.Application.Common;
using AuthenticationService.Application.Dtos;
using MediatR;

namespace AuthenticationService.Application.Commands;

/// <summary>Signs the caller into the shared read-only demo account. Takes no input on purpose:
/// which account that is comes from server config, never from the request.</summary>
public record DemoLoginCommand : IRequest<ServiceResult<AuthTokens>>;
