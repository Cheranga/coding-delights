using Orders.Api.Domain;

namespace Orders.Api.Features;

/// <summary>Describes the current state of an order.</summary>
/// <param name="Id">The order identifier.</param>
/// <param name="CustomerId">The customer identifier.</param>
/// <param name="Status">The order status.</param>
/// <param name="CreatedAtUtc">The creation time.</param>
/// <param name="CompletedAtUtc">The completion time, if any.</param>
/// <param name="RejectionReason">The reason for rejection, if any.</param>
/// <param name="Lines">The requested items.</param>
public sealed record OrderResponse(
    Guid Id,
    string CustomerId,
    OrderStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? RejectionReason,
    IReadOnlyList<OrderLineResponse> Lines
);

/// <summary>Describes an order line.</summary>
/// <param name="Sku">The SKU.</param>
/// <param name="Quantity">The requested quantity.</param>
public sealed record OrderLineResponse(string Sku, int Quantity);

internal static class OrderResponseMapper
{
    internal static OrderResponse ToResponse(Order order) =>
        new(
            order.Id,
            order.CustomerId,
            order.Status,
            order.CreatedAtUtc,
            order.CompletedAtUtc,
            order.RejectionReason,
            order.Lines.Select(x => new OrderLineResponse(x.Sku, x.Quantity)).ToArray()
        );
}
