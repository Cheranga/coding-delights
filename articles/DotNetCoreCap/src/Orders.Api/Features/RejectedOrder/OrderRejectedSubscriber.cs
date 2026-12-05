using DotNetCore.CAP;
using Microsoft.EntityFrameworkCore;
using Orders.Api.Domain;
using Orders.Api.Infrastructure.Persistence;
using Orders.Contracts.V1;

namespace Orders.Api.Features.RejectedOrder;

/// <summary>Handles inventory events indicating an order has been rejected.</summary>
/// <param name="db">The orders database context.</param>
public sealed class OrderRejectedSubscriber(OrdersDbContext db) : ICapSubscribe
{
    /// <summary>Marks an order rejected with its reason.</summary>
    /// <param name="message">The rejection event.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the update.</returns>
    [CapSubscribe(OrderEventNames.Rejected)]
    public async Task HandleAsync(OrderRejected message, CancellationToken cancellationToken)
    {
        var completedAt = DateTimeOffset.UtcNow;
        var updated = await db
            .Orders.Where(x => x.Id == message.OrderId)
            .Where(x => x.Status == OrderStatus.Created || x.Status == OrderStatus.AwaitingStock)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(x => x.Status, OrderStatus.Rejected)
                        .SetProperty(x => x.CompletedAtUtc, completedAt)
                        .SetProperty(x => x.RejectionReason, message.Reason),
                cancellationToken
            );
        if (updated == 0 && !await db.Orders.AnyAsync(x => x.Id == message.OrderId, cancellationToken))
            throw new InvalidOperationException($"Order {message.OrderId} was not found for inventory outcome.");
    }
}
