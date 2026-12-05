using Microsoft.Extensions.DependencyInjection;

namespace Orders.Inventory.Service.Domain;

/// <summary>Resolves an inventory outcome handler from the current service scope.</summary>
/// <param name="services">The scoped service provider.</param>
public sealed class InventoryOutcomeHandlerFactory(IServiceProvider services)
{
    /// <summary>Gets the handler registered for the given outcome.</summary>
    /// <param name="outcome">The inventory decision.</param>
    /// <returns>The scoped handler for the outcome.</returns>
    public IInventoryOutcomeHandler GetHandler(InventoryOutcome outcome) =>
        services.GetRequiredKeyedService<IInventoryOutcomeHandler>(outcome);
}
