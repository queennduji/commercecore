using AuthenticationService.Application.Commands;
using AuthenticationService.Application.Common;
using AuthenticationService.Application.Dtos;
using AuthenticationService.Infrastructure.Services;
using MediatR;

namespace AuthenticationService.Infrastructure.Handlers;

/// <summary>No UserLoggedIn event here, unlike LoginCommandHandler - anonymous visitors sharing one
/// account aren't a user logging in, and publishing them would only add noise to the topic.</summary>
public class DemoLoginCommandHandler : IRequestHandler<DemoLoginCommand, ServiceResult<AuthTokens>>
{
    private readonly DemoAccountResolver _demoAccounts;
    private readonly TokenIssuer _tokenIssuer;

    public DemoLoginCommandHandler(DemoAccountResolver demoAccounts, TokenIssuer tokenIssuer)
    {
        _demoAccounts = demoAccounts;
        _tokenIssuer = tokenIssuer;
    }

    public async Task<ServiceResult<AuthTokens>> Handle(DemoLoginCommand request, CancellationToken cancellationToken)
    {
        var user = await _demoAccounts.FindAsync();
        if (user is null)
        {
            return ServiceResult<AuthTokens>.Failure("The demo is not available.");
        }

        return ServiceResult<AuthTokens>.Success(await _tokenIssuer.IssueTokensAsync(user, cancellationToken));
    }
}
