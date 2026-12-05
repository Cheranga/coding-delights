using DotNetCore.CAP;
using FluentValidation;
using Orders.Contracts.V1;
using Orders.Inventory.Service.Domain;
using Orders.Inventory.Service.Infrastructure.Persistence;

namespace Orders.Inventory.Service.Features.SubmittedOrders;

/// <summary>Processes order submissions and publishes their inventory outcome.</summary>
/// <param name="db">The inventory database context.</param>
/// <param name="publisher">The CAP publisher.</param>
/// <param name="handlerFactory">The factory for inventory outcome handlers.</param>
/// <param name="validator">The submitted event validator.</param>
public sealed class OrderSubmittedSubscriber(
    InventoryDbContext db,
    ICapPublisher publisher,
    InventoryOutcomeHandlerFactory handlerFactory,
    IValidator<OrderSubmitted> validator
) : ICapSubscribe
{
    /// <summary>Reserves, rejects, or requests simulated replenishment for the whole order.</summary>
    /// <param name="message">The submitted order event.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    [CapSubscribe(OrderEventNames.Submitted)]
    public async Task HandleAsync(OrderSubmitted message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await validator.ValidateAndThrowAsync(message, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(publisher, cancellationToken: cancellationToken);
        var outcome = Decide(message.Items, Random.Shared.Next(2) == 1);
        await handlerFactory.GetHandler(outcome).HandleAsync(message, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Chooses the outcome for validated order lines.</summary>
    /// <param name="items">The validated order lines.</param>
    /// <param name="stockAvailable">The simulated stock availability.</param>
    /// <returns>The inventory outcome.</returns>
    public static InventoryOutcome Decide(IReadOnlyList<OrderItem> items, bool stockAvailable) =>
        items.Any(item => item.Quantity > 10) ? InventoryOutcome.Rejected
        : stockAvailable ? InventoryOutcome.Fulfilled
        : InventoryOutcome.AwaitingStock;
}
