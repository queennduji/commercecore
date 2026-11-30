using AuthenticationService.Application.Queries;
using AuthenticationService.Infrastructure.Services;
using MediatR;

namespace AuthenticationService.Infrastructure.Handlers;

public class DemoStatusQueryHandler : IRequestHandler<DemoStatusQuery, bool>
{
    private readonly DemoAccountResolver _demoAccounts;

    public DemoStatusQueryHandler(DemoAccountResolver demoAccounts)
    {
        _demoAccounts = demoAccounts;
    }

    public async Task<bool> Handle(DemoStatusQuery request, CancellationToken cancellationToken) =>
        await _demoAccounts.FindAsync() is not null;
}
