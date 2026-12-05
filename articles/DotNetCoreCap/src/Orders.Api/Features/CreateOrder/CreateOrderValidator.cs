using FluentValidation;
using Orders.Contracts.V1;

namespace Orders.Api.Features.CreateOrder;

/// <summary>Validates an order request before it is saved.</summary>
public sealed class CreateOrderValidator : AbstractValidator<CreateOrderRequest>
{
    /// <summary>Defines the order validation rules.</summary>
    public CreateOrderValidator()
    {
        RuleFor(x => x.CustomerId).Cascade(CascadeMode.Stop).NotEmpty().Must(x => !string.IsNullOrWhiteSpace(x)).MaximumLength(256);
        RuleFor(x => x.Lines)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(x => x!.Count is >= 1 and <= 50)
            .WithMessage("Supply between 1 and 50 order lines.")
            .Must(x =>
                x!.Where(line => line?.Sku is not null).Select(line => line!.Sku!).Distinct(StringComparer.Ordinal).Count()
                == x!.Count(line => line?.Sku is not null)
            )
            .WithMessage("Each SKU must be distinct.");
        RuleForEach(x => x.Lines)
            .NotNull()
            .ChildRules(line =>
            {
                line.RuleFor(x => x!.Sku)
                    .Cascade(CascadeMode.Stop)
                    .NotEmpty()
                    .Matches(OrderItem.SkuPattern)
                    .WithMessage("SKU must be ITEM- followed by exactly six digits.");
                line.RuleFor(x => x!.Quantity).InclusiveBetween(1, 100);
            });
    }
}
