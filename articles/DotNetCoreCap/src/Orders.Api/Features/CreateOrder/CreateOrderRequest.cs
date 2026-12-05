namespace Orders.Api.Features.CreateOrder;

/// <summary>Contains the customer and requested order items.</summary>
/// <param name="CustomerId">The customer identifier.</param>
/// <param name="Lines">The requested items.</param>
public sealed record CreateOrderRequest(string? CustomerId, List<CreateOrderLineRequest?>? Lines);

/// <summary>Contains a requested SKU and quantity.</summary>
/// <param name="Sku">The SKU.</param>
/// <param name="Quantity">The requested quantity.</param>
public sealed record CreateOrderLineRequest(string? Sku, int Quantity);
