using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Orders.Inventory.Service.Domain;

namespace Orders.Inventory.Service.Infrastructure.Persistence.Configurations;

/// <summary>Configures the reservation entity's database mapping.</summary>
internal sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("Reservations", "inventory");
        builder.HasKey(x => new { x.OrderId, x.Sku });
        builder.Property(x => x.Sku).HasMaxLength(11);
    }
}
