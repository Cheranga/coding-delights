namespace Orders.Api.Domain;

/// <summary>Represents a requested quantity of a SKU within an order.</summary>
public sealed class OrderLine
{
    /// <summary>Gets or sets the associated order identifier.</summary>
    public Guid OrderId { get; set; }

    /// <summary>Gets or sets the requested SKU.</summary>
    public required string Sku { get; set; }

    /// <summary>Gets or sets the requested quantity.</summary>
    public int Quantity { get; set; }
}
