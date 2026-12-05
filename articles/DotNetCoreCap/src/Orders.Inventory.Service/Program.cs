using FluentValidation;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orders.Contracts.V1;
using Orders.Inventory.Service.Domain;
using Orders.Inventory.Service.Features;
using Orders.Inventory.Service.Features.AwaitingStock;
using Orders.Inventory.Service.Features.FullfilledOrder;
using Orders.Inventory.Service.Features.RejectedOrder;
using Orders.Inventory.Service.Features.RequestReplenishment;
using Orders.Inventory.Service.Features.SubmittedOrders;
using Orders.Inventory.Service.Infrastructure.Persistence;

var builder = Host.CreateApplicationBuilder(args);
builder
    .Configuration.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables()
    .AddUserSecrets<Program>(optional: true, reloadOnChange: true);
builder.Configuration.AddUserSecrets<Program>();
var connectionString =
    builder.Configuration.GetConnectionString("InventoryDb")
    ?? throw new InvalidOperationException("ConnectionStrings:InventoryDb is required.");
if (builder.Configuration["Database:SqlPassword"] is { } sqlPassword)
{
    connectionString = new SqlConnectionStringBuilder(connectionString) { Password = sqlPassword }.ConnectionString;
}
var broker =
    builder.Configuration.GetConnectionString("AzureServiceBus")
    ?? throw new InvalidOperationException("ConnectionStrings:AzureServiceBus is required.");

builder.Services.AddDbContext<InventoryDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddKeyedScoped<IInventoryOutcomeHandler, RejectedOrderHandler>(InventoryOutcome.Rejected);
builder.Services.AddKeyedScoped<IInventoryOutcomeHandler, AwaitingStockOrderHandler>(InventoryOutcome.AwaitingStock);
builder.Services.AddKeyedScoped<IInventoryOutcomeHandler, FulfilledOrderHandler>(InventoryOutcome.Fulfilled);
builder.Services.AddScoped<InventoryOutcomeHandlerFactory>();
builder.Services.AddScoped<IValidator<OrderSubmitted>, OrderSubmittedValidator>();
builder.Services.AddScoped<OrderSubmittedSubscriber>();
builder.Services.AddScoped<StockReplenishmentSubscriber>();
builder.Services.AddCap(options =>
{
    options.DefaultGroupName = "orders-inventory-service";
    options.UseSqlServer(sql =>
    {
        sql.ConnectionString = connectionString;
        sql.Schema = "cap_inventory";
    });
    options.UseAzureServiceBus(bus =>
    {
        bus.ConnectionString = broker;
        bus.TopicPath = "inventory-work";
        bus.AutoProvision = false;
        bus.ConfigureCustomProducer<OrderFulfilled>(producer => producer.UseTopic("order-status"));
        bus.ConfigureCustomProducer<OrderRejected>(producer => producer.UseTopic("order-status"));
        bus.ConfigureCustomProducer<OrderAwaitingStock>(producer => producer.UseTopic("order-status"));
    });
});
await builder.Build().RunAsync();
