using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Orders.Api.Domain;

namespace Orders.Api.Infrastructure.Persistence.Configurations;

/// <summary>Configures the order entity's database mapping.</summary>
internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders", "orders");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedOnAdd();
        builder.Property(x => x.CustomerId).HasMaxLength(256).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasColumnType("varchar(16)");
        builder.Property(x => x.RejectionReason).HasMaxLength(512);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.NoAction);
    }
}
