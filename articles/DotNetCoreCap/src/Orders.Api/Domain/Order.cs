namespace Orders.Api.Domain;

/// <summary>Represents an order and its requested items.</summary>
public sealed class Order
{
    /// <summary>Gets or sets the order identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the customer identifier.</summary>
    public required string CustomerId { get; set; }

    /// <summary>Gets or sets the order status.</summary>
    public OrderStatus Status { get; set; }

    /// <summary>Gets or sets when the order was created in UTC.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets when the order reached a final status.</summary>
    public DateTimeOffset? CompletedAtUtc { get; set; }

    /// <summary>Gets or sets the rejection reason, if applicable.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>Gets or sets the requested items.</summary>
    public List<OrderLine> Lines { get; set; } = [];
}
