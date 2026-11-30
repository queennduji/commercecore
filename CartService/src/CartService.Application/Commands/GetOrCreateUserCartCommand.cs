using CartService.Application.Common;
using CartService.Application.Dtos;
using MediatR;

namespace CartService.Application.Commands;

/// <summary>Gets the authenticated caller's own cart (Id == UserId, deterministic), creating an
/// empty one if this is their first visit.</summary>
/// <param name="KeepIndefinitely">For the read-only demo account: its cart is filled once and can
/// never be written again, so the normal write-refreshed TTL would eventually empty it.</param>
public record GetOrCreateUserCartCommand(Guid UserId, bool KeepIndefinitely = false) : IRequest<ServiceResult<CartDto>>;
