using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Orders.Api.Features;
using Orders.Api.Features.AwaitingStock;
using Orders.Api.Features.CreateOrder;
using Orders.Api.Features.FullfilledOrder;
using Orders.Api.Features.RejectedOrder;
using Orders.Api.Infrastructure.Persistence;
using Orders.Contracts.V1;

var builder = WebApplication.CreateBuilder(args);
var connectionString =
    builder.Configuration.GetConnectionString("OrdersDb") ?? throw new InvalidOperationException("ConnectionStrings:OrdersDb is required.");
if (builder.Configuration["Database:SqlPassword"] is { } sqlPassword)
{
    connectionString = new SqlConnectionStringBuilder(connectionString) { Password = sqlPassword }.ConnectionString;
}
var broker =
    builder.Configuration.GetConnectionString("AzureServiceBus")
    ?? throw new InvalidOperationException("ConnectionStrings:AzureServiceBusis required.");

builder.Services.AddDbContext<OrdersDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddScoped<IValidator<CreateOrderRequest>, CreateOrderValidator>();
builder.Services.AddScoped<OrderAwaitingStockSubscriber>();
builder.Services.AddScoped<OrderFulfilledSubscriber>();
builder.Services.AddScoped<OrderRejectedSubscriber>();
builder.Services.AddCap(options =>
{
    options.DefaultGroupName = "orders-api";
    options.UseSqlServer(sql =>
    {
        sql.ConnectionString = connectionString;
        sql.Schema = "cap_orders";
    });
    options.UseAzureServiceBus(bus =>
    {
        bus.ConnectionString = broker;
        bus.TopicPath = "order-status";
        bus.AutoProvision = false;
        bus.ConfigureCustomProducer<OrderSubmitted>(producer => producer.UseTopic("inventory-work"));
    });
});
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapOrderEndpoints();
await app.RunAsync();
