using Orders.Api.Features.CreateOrder;
using Orders.Api.Features.GetOrder;

namespace Orders.Api.Features;

/// <summary>Maps order creation and lookup endpoints.</summary>
public static class OrderEndpoints
{
    /// <summary>Maps the order endpoints.</summary>
    /// <param name="app">The endpoint route builder.</param>
    public static void MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/orders").WithTags("Orders");
        group.MapCreateOrder();
        group.MapGetOrder();
    }
}
