namespace Orders.Contracts.V1;

/// <summary>CAP event names shared by both services and matched to their contract type names.</summary>
public static class OrderEventNames
{
    /// <summary>An order is ready for inventory processing.</summary>
    public const string Submitted = nameof(OrderSubmitted);

    /// <summary>Inventory reservations were created.</summary>
    public const string Fulfilled = nameof(OrderFulfilled);

    /// <summary>Inventory rejected an order.</summary>
    public const string Rejected = nameof(OrderRejected);

    /// <summary>An order is waiting for stock replenishment.</summary>
    public const string AwaitingStock = nameof(OrderAwaitingStock);
}

/// <summary>One SKU and quantity in an order event.</summary>
/// <param name="Sku">The SKU.</param>
/// <param name="Quantity">The requested quantity.</param>
public sealed record OrderItem(string Sku, int Quantity)
{
    /// <summary>The required format for SKU strings.</summary>
    public const string SkuPattern = @"\AITEM-[0-9]{6}\z";
}

/// <summary>Requests inventory processing for an order.</summary>
/// <param name="EventId">The stable event identifier.</param>
/// <param name="OrderId">The order identifier.</param>
/// <param name="Items">The requested items.</param>
public sealed record OrderSubmitted(Guid EventId, Guid OrderId, IReadOnlyList<OrderItem> Items);

/// <summary>Reports that all items were reserved.</summary>
/// <param name="EventId">The stable event identifier.</param>
/// <param name="OrderId">The order identifier.</param>
public sealed record OrderFulfilled(Guid EventId, Guid OrderId);

/// <summary>Reports that an order was rejected.</summary>
/// <param name="EventId">The stable event identifier.</param>
/// <param name="OrderId">The order identifier.</param>
/// <param name="Reason">The reason the order was rejected.</param>
public sealed record OrderRejected(Guid EventId, Guid OrderId, string Reason);

/// <summary>Reports that an order is waiting for stock.</summary>
/// <param name="EventId">The stable event identifier.</param>
/// <param name="OrderId">The order identifier.</param>
public sealed record OrderAwaitingStock(Guid EventId, Guid OrderId);
