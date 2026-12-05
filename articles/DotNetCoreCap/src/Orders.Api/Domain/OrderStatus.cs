namespace Orders.Api.Domain;

/// <summary>Represents the lifecycle of an order.</summary>
public enum OrderStatus
{
    /// <summary>The order is awaiting inventory processing.</summary>
    Created,

    /// <summary>The order is waiting for stock replenishment.</summary>
    AwaitingStock,

    /// <summary>The order was fulfilled.</summary>
    Fulfilled,

    /// <summary>The order could not be fulfilled.</summary>
    Rejected,
}
