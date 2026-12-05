using FluentValidation;
using Orders.Contracts.V1;

namespace Orders.Inventory.Service.Features.SubmittedOrders;

/// <summary>Validates an order event before inventory processing.</summary>
public sealed class OrderSubmittedValidator : AbstractValidator<OrderSubmitted>
{
    /// <summary>Defines the submitted event validation rules.</summary>
    public OrderSubmittedValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.Items)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(items => items.Count is >= 1 and <= 50)
            .WithMessage("Supply between 1 and 50 order items.")
            .Must(items =>
                items.Where(item => item?.Sku is not null).Select(item => item.Sku).Distinct(StringComparer.Ordinal).Count()
                == items.Count(item => item?.Sku is not null)
            )
            .WithMessage("Each SKU must be distinct.");
        RuleForEach(x => x.Items)
            .NotNull()
            .ChildRules(item =>
            {
                item.RuleFor(x => x.Sku)
                    .Cascade(CascadeMode.Stop)
                    .NotNull()
                    .Matches(OrderItem.SkuPattern)
                    .WithMessage("SKU must be ITEM- followed by exactly six digits.");
                item.RuleFor(x => x.Quantity).InclusiveBetween(1, 100);
            });
    }
}
