using DotNetCore.CAP;
using Orders.Contracts.V1;
using Orders.Inventory.Service.Domain;
using Orders.Inventory.Service.Features.SubmittedOrders;

namespace Orders.Inventory.Service.Features.RejectedOrder;

/// <summary>Publishes the outcome for an order exceeding the quantity limit.</summary>
/// <param name="publisher">The CAP publisher participating in the subscriber's transaction.</param>
public sealed class RejectedOrderHandler(ICapPublisher publisher) : IInventoryOutcomeHandler
{
    /// <summary>Publishes the rejection event.</summary>
    /// <param name="message">The submitted order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the publication.</returns>
    public Task HandleAsync(OrderSubmitted message, CancellationToken cancellationToken) =>
        publisher.PublishAsync(
            OrderEventNames.Rejected,
            new OrderRejected(Guid.NewGuid(), message.OrderId, "An item quantity exceeds 10."),
            cancellationToken: cancellationToken
        );
}
