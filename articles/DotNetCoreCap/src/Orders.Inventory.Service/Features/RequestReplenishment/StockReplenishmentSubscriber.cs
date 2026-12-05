using DotNetCore.CAP;
using Microsoft.Extensions.Logging;

namespace Orders.Inventory.Service.Features.RequestReplenishment;

/// <summary>Demonstrates an internal consumer without placing a real stock order.</summary>
/// <param name="logger">The application logger.</param>
public sealed class StockReplenishmentSubscriber(ILogger<StockReplenishmentSubscriber> logger) : ICapSubscribe
{
    /// <summary>Logs the simulated replenishment request.</summary>
    /// <param name="message">The replenishment request.</param>
    [CapSubscribe(nameof(StockReplenishmentRequested), Group = "stock-ordering")]
    public void Handle(StockReplenishmentRequested message)
    {
        logger.LogInformation(
            "Simulated replenishment requested for order {OrderId}, event {EventId}, items {@Items}. No stock order was placed.",
            message.OrderId,
            message.EventId,
            message.Items
        );
    }
}
