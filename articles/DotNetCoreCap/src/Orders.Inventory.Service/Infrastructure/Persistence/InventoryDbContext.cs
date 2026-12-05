using Microsoft.EntityFrameworkCore;
using Orders.Inventory.Service.Domain;
using Orders.Inventory.Service.Infrastructure.Persistence.Configurations;

namespace Orders.Inventory.Service.Infrastructure.Persistence;

/// <summary>Stores reservations in the inventory schema.</summary>
/// <param name="options">The database options.</param>
public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    /// <summary>Gets the reservations.</summary>
    public DbSet<Reservation> Reservations => Set<Reservation>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new ReservationConfiguration());
    }
}
