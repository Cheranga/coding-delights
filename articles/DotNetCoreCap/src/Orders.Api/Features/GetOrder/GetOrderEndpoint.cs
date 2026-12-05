using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orders.Api.Infrastructure.Persistence;

namespace Orders.Api.Features.GetOrder;

/// <summary>Maps and handles order lookups.</summary>
public static class GetOrderEndpoint
{
    /// <summary>Maps the get-order endpoint within the order route group.</summary>
    /// <param name="group">The order route group.</param>
    public static void MapGetOrder(this RouteGroupBuilder group)
    {
        group.MapGet("/{orderId:guid}", GetAsync).WithName("GetOrder").WithSummary("Get an order");
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> GetAsync(
        Guid orderId,
        OrdersDbContext db,
        CancellationToken cancellationToken
    )
    {
        var order = await db.Orders.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == orderId, cancellationToken);
        return order is null ? TypedResults.NotFound() : TypedResults.Ok(OrderResponseMapper.ToResponse(order));
    }
}
