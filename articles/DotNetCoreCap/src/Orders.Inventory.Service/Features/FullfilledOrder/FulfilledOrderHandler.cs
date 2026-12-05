using DotNetCore.CAP;
using Orders.Contracts.V1;
using Orders.Inventory.Service.Domain;
using Orders.Inventory.Service.Features.SubmittedOrders;
using Orders.Inventory.Service.Infrastructure.Persistence;

namespace Orders.Inventory.Service.Features.FullfilledOrder;

/// <summary>Records reservations and publishes a fulfillment outcome.</summary>
/// <param name="db">The inventory context participating in the subscriber's transaction.</param>
/// <param name="publisher">The CAP publisher participating in the subscriber's transaction.</param>
public sealed class FulfilledOrderHandler(InventoryDbContext db, ICapPublisher publisher) : IInventoryOutcomeHandler
{
    /// <summary>Reserves all items and publishes the fulfillment event.</summary>
    /// <param name="message">The submitted order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the reservation and publication.</returns>
    public async Task HandleAsync(OrderSubmitted message, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        db.Reservations.AddRange(message.Items.Select(x => new Reservation(message.OrderId, x.Sku, x.Quantity, now)));
        await db.SaveChangesAsync(cancellationToken);
        await publisher.PublishAsync(
            OrderEventNames.Fulfilled,
            new OrderFulfilled(Guid.NewGuid(), message.OrderId),
            cancellationToken: cancellationToken
        );
    }
}
