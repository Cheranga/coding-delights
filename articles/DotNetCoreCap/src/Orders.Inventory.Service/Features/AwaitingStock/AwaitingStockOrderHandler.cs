using DotNetCore.CAP;
using Orders.Contracts.V1;
using Orders.Inventory.Service.Domain;
using Orders.Inventory.Service.Features.RequestReplenishment;
using Orders.Inventory.Service.Features.SubmittedOrders;

namespace Orders.Inventory.Service.Features.AwaitingStock;

/// <summary>Publishes the simulated replenishment request and waiting status.</summary>
/// <param name="publisher">The CAP publisher participating in the subscriber's transaction.</param>
public sealed class AwaitingStockOrderHandler(ICapPublisher publisher) : IInventoryOutcomeHandler
{
    /// <summary>Publishes both events for an order waiting for stock.</summary>
    /// <param name="message">The submitted order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the publications.</returns>
    public async Task HandleAsync(OrderSubmitted message, CancellationToken cancellationToken)
    {
        await publisher.PublishAsync(
            nameof(StockReplenishmentRequested),
            new StockReplenishmentRequested(Guid.NewGuid(), message.OrderId, message.Items),
            cancellationToken: cancellationToken
        );
        await publisher.PublishAsync(
            OrderEventNames.AwaitingStock,
            new OrderAwaitingStock(Guid.NewGuid(), message.OrderId),
            cancellationToken: cancellationToken
        );
    }
}
