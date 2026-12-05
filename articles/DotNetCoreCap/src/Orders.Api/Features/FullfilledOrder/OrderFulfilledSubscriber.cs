using DotNetCore.CAP;
using Microsoft.EntityFrameworkCore;
using Orders.Api.Domain;
using Orders.Api.Infrastructure.Persistence;
using Orders.Contracts.V1;

namespace Orders.Api.Features.FullfilledOrder;

/// <summary>Handles inventory events indicating an order has been fulfilled.</summary>
/// <param name="db">The orders database context.</param>
public sealed class OrderFulfilledSubscriber(OrdersDbContext db) : ICapSubscribe
{
    /// <summary>Marks an order fulfilled.</summary>
    /// <param name="message">The fulfillment event.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the update.</returns>
    [CapSubscribe(OrderEventNames.Fulfilled)]
    public async Task HandleAsync(OrderFulfilled message, CancellationToken cancellationToken)
    {
        var completedAt = DateTimeOffset.UtcNow;
        var updated = await db
            .Orders.Where(x => x.Id == message.OrderId)
            .Where(x => x.Status == OrderStatus.Created || x.Status == OrderStatus.AwaitingStock)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(x => x.Status, OrderStatus.Fulfilled)
                        .SetProperty(x => x.CompletedAtUtc, completedAt)
                        .SetProperty(x => x.RejectionReason, (string?)null),
                cancellationToken
            );
        if (updated == 0 && !await db.Orders.AnyAsync(x => x.Id == message.OrderId, cancellationToken))
            throw new InvalidOperationException($"Order {message.OrderId} was not found for inventory outcome.");
    }
}
