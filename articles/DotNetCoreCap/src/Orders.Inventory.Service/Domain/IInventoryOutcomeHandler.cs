using Orders.Contracts.V1;

namespace Orders.Inventory.Service.Domain;

/// <summary>Handles one outcome of the inventory decision.</summary>
public interface IInventoryOutcomeHandler
{
    /// <summary>Handles the submitted order within the subscriber's transaction.</summary>
    /// <param name="message">The submitted order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the handling operation.</returns>
    Task HandleAsync(OrderSubmitted message, CancellationToken cancellationToken);
}
