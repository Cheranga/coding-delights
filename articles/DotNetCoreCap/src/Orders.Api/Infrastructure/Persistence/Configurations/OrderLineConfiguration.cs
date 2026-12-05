using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Orders.Api.Domain;

namespace Orders.Api.Infrastructure.Persistence.Configurations;

/// <summary>Configures the order line entity's database mapping.</summary>
internal sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable("OrderLines", "orders");
        builder.HasKey(x => new { x.OrderId, x.Sku });
        builder.Property(x => x.Sku).HasMaxLength(11);
    }
}
