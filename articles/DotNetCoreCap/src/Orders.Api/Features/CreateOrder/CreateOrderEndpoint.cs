using DotNetCore.CAP;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Orders.Api.Domain;
using Orders.Api.Infrastructure.Persistence;
using Orders.Contracts.V1;

namespace Orders.Api.Features.CreateOrder;

/// <summary>Maps and handles order creation.</summary>
public static class CreateOrderEndpoint
{
    /// <summary>Maps the create-order endpoint within the order route group.</summary>
    /// <param name="group">The order route group.</param>
    public static void MapCreateOrder(this RouteGroupBuilder group)
    {
        group.MapPost("/", CreateAsync).WithName("CreateOrder").WithSummary("Create an order").ProducesValidationProblem();
    }

    private static async Task<Results<CreatedAtRoute<OrderResponse>, ValidationProblem>> CreateAsync(
        CreateOrderRequest request,
        IValidator<CreateOrderRequest> validator,
        OrdersDbContext db,
        ICapPublisher publisher,
        CancellationToken cancellationToken
    )
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = validation
                .Errors.GroupBy(x => x.PropertyName)
                .ToDictionary(x => x.Key, x => x.Select(error => error.ErrorMessage).ToArray());
            return TypedResults.ValidationProblem(errors);
        }

        var order = new Order
        {
            CustomerId = request.CustomerId!,
            Status = OrderStatus.Created,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            Lines = request.Lines!.Select(x => new OrderLine { Sku = x!.Sku!, Quantity = x.Quantity }).ToList(),
        };
        await using var transaction = await db.Database.BeginTransactionAsync(publisher, cancellationToken: cancellationToken);
        db.Orders.Add(order);
        await db.SaveChangesAsync(cancellationToken);
        var message = new OrderSubmitted(Guid.NewGuid(), order.Id, order.Lines.Select(x => new OrderItem(x.Sku, x.Quantity)).ToArray());
        await publisher.PublishAsync(OrderEventNames.Submitted, message, cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.CreatedAtRoute(OrderResponseMapper.ToResponse(order), "GetOrder", new { orderId = order.Id });
    }
}
