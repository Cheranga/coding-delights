using Orders.Contracts.V1;

namespace Orders.Inventory.Service.Features.RequestReplenishment;

/// <summary>Requests simulated stock replenishment within the inventory service.</summary>
/// <param name="EventId">The stable event identifier.</param>
/// <param name="OrderId">The order waiting for stock.</param>
/// <param name="Items">The items requested for the order.</param>
public sealed record StockReplenishmentRequested(Guid EventId, Guid OrderId, IReadOnlyList<OrderItem> Items);
