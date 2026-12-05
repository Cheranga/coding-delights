using DotNetCore.CAP;
using Microsoft.EntityFrameworkCore;
using Orders.Api.Domain;
using Orders.Api.Infrastructure.Persistence;
using Orders.Contracts.V1;

namespace Orders.Api.Features.AwaitingStock;

/// <summary>Handles inventory events indicating an order is waiting for stock.</summary>
/// <param name="db">The orders database context.</param>
public sealed class OrderAwaitingStockSubscriber(OrdersDbContext db) : ICapSubscribe
{
    /// <summary>Marks an order as waiting for stock.</summary>
    /// <param name="message">The waiting event.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the update.</returns>
    [CapSubscribe(OrderEventNames.AwaitingStock)]
    public async Task HandleAsync(OrderAwaitingStock message, CancellationToken cancellationToken)
    {
        var updated = await db
            .Orders.Where(x => x.Id == message.OrderId)
            .Where(x => x.Status == OrderStatus.Created)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(x => x.Status, OrderStatus.AwaitingStock)
                        .SetProperty(x => x.CompletedAtUtc, (DateTimeOffset?)null)
                        .SetProperty(x => x.RejectionReason, (string?)null),
                cancellationToken
            );
        if (updated == 0 && !await db.Orders.AnyAsync(x => x.Id == message.OrderId, cancellationToken))
            throw new InvalidOperationException($"Order {message.OrderId} was not found for inventory outcome.");
    }
}
