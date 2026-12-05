namespace Orders.Inventory.Service.Domain;

/// <summary>Represents an accepted reservation for one order item.</summary>
/// <param name="OrderId">The order associated with the reservation.</param>
/// <param name="Sku">The reserved SKU.</param>
/// <param name="Quantity">The reserved quantity.</param>
/// <param name="CreatedAtUtc">When the reservation was created, in UTC.</param>
public sealed record Reservation(Guid OrderId, string Sku, int Quantity, DateTimeOffset CreatedAtUtc);

/// <summary>Possible outcomes of the demo inventory decision.</summary>
public enum InventoryOutcome
{
    /// <summary>The order exceeds the demo quantity limit.</summary>
    Rejected,

    /// <summary>The order can be reserved.</summary>
    Fulfilled,

    /// <summary>The order requires simulated replenishment.</summary>
    AwaitingStock,
}
