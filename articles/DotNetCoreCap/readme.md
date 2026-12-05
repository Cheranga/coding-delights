# Your Order Was Saved. Did Inventory Hear About It?

*A small .NET demo of transactional messaging with DotNetCore.CAP, SQL Server, and Azure Service Bus.*

Imagine your API saves an order, then crashes before telling Inventory about it. The customer has an order. Inventory has no idea it exists.

That little gap between a database write and a message publish is what we'll explore. We'll follow an order through two .NET services, see how CAP's outbox helps, and run the whole thing locally.

You don't need a full commerce platform to see the idea in action. This demo keeps the business rules simple so we can focus on the messaging.

## The players in our order's journey

Here's who's involved in our order's journey:

- The **Orders API** accepts orders and reports their status.
- The **Inventory service** rejects an order if any line exceeds 10. Otherwise it randomly simulates stock availability and either reserves the order or requests simulated replenishment.
- **DotNetCore.CAP** persists outgoing messages with application data and delivers them through the broker.
- **SQL Server** stores each service’s data in a separate database.
- **DbUp** applies each service’s SQL scripts; EF Core handles application data access.
- The **Azure Service Bus emulator** provides a local message broker.

The API accepts quantities from 1 to 100, so an order with quantity 11 is valid at first. Inventory rejects it later. Each order starts as `Created` and can become `Fulfilled`, `Rejected`, or `AwaitingStock`. For now, replenishment just logs a request, so waiting orders stay waiting.

Here's how the pieces connect:

```mermaid
flowchart LR
    Client -->|POST /orders| API[Orders API]
    API -->|OrderSubmitted| Work[inventory-work topic]
    Work --> Inventory[Inventory order handler]
    Inventory -->|StockReplenishmentRequested| Work
    Work --> Replenishment[Replenishment handler]
    Inventory -->|OrderAwaitingStock / OrderFulfilled / OrderRejected| Status[order-status topic]
    Status --> API
    Client -->|GET /orders/id| API
    API --> OrdersDB[(Orders database)]
    Inventory --> InventoryDB[(Inventory database)]
```

## Two writes, one tricky gap

At first glance, saving an order and publishing an event seems easy:

1. Save the order to SQL Server.
2. Publish `OrderSubmitted` to the broker.

The catch? SQL Server and the broker are separate systems. If the process fails between those steps, the saved order is stranded. Swap the steps around and you risk telling Inventory about an order that was never saved.

CAP gives us a helping hand with the **outbox pattern**: it stores the outgoing message in SQL Server as part of the same transaction as the order. After the transaction commits, CAP delivers the message to the broker and can retry if needed.

```mermaid
sequenceDiagram
    participant API as Orders API
    participant DB as Orders database
    participant CAP
    participant Bus as Service Bus
    API->>DB: Begin CAP-enabled transaction
    API->>DB: Save order and lines
    API->>CAP: Publish OrderSubmitted
    CAP->>DB: Store outgoing message
    API->>DB: Commit
    CAP->>Bus: Deliver committed message
```

The order and outbox record succeed or fail together. Broker delivery happens after commit, so we don't need a distributed transaction spanning SQL Server and the network.

One important distinction: the outbox doesn't mean “exactly once.” Messages can arrive more than once, so consumers still need to handle duplicates safely.

## One SQL Server, two homes for data

Our services share a local SQL Server instance, but each gets its own database:

| Database | Application schema | CAP storage schema | Owned by |
|---|---|---|---|
| `Orders` | `orders` | `cap_orders` | Orders API |
| `Inventory` | `inventory` | `cap_inventory` | Inventory service |

Each service has its own EF Core `DbContext`, and CAP uses that service's database too. That puts application writes and CAP records inside the same local transaction boundary.

This keeps ownership clear for our demo. The databases still share one SQL Server instance, though, so this isn't the same as separate servers or a production security boundary.

Who creates the tables? CAP creates its own `Published` and `Received` tables under its configured schema when each service starts; DbUp creates the application schemas and tables. Make sure the SQL login has permission to create the database and the objects each service needs.

## One order, three possible endings

Submitting an order starts the story; it doesn't finish it. The Orders API validates the request, saves the order as `Created`, and records `OrderSubmitted` in CAP's outbox in one transaction. Once that's committed, CAP delivers the event and Inventory takes over.

Inventory checks the message with FluentValidation before opening its own transaction. Then it picks one outcome for the **whole order**:

| Outcome | What triggers it? | What Inventory does |
|---|---|---|
| **Rejected** | Any item quantity exceeds 10 | Publishes `OrderRejected`; reserves nothing. |
| **Fulfilled** | Every quantity is at most 10 and simulated stock is available | Saves all reservations and publishes `OrderFulfilled`. |
| **Awaiting stock** | Every quantity is at most 10 but simulated stock is unavailable | Publishes `StockReplenishmentRequested` and `OrderAwaitingStock`; reserves nothing. |

Stock availability is random on purpose: it gives us different event paths to explore without building a real stock system.

### One decision, one transaction

One CAP subscriber makes the decision. An enum-keyed factory finds the matching scoped handler, which runs inside the subscriber's transaction. These are ordinary services—not three subscribers independently deciding the order's fate.

Here's the useful bit: **reservation writes, when needed, and outgoing outbox records commit together**. CAP delivers the messages after commit.

### Two messages, two audiences

The shortage path gives us two kinds of communication to watch. `StockReplenishmentRequested` goes to a separate CAP group in the Inventory service, where a handler logs the items. `OrderAwaitingStock` goes to the Orders API to update the order's status. The replenishment handler is deliberately log-only: it doesn't order stock or resume the waiting order.

The API has a dedicated subscriber for each status event. An order can move from `Created` to `AwaitingStock`, or from either state to `Fulfilled` or `Rejected`. Once fulfilled or rejected, it stays that way—even if a waiting event arrives late.

**What if a message arrives twice?** This demo doesn't deduplicate submitted events. A redelivery can rerun the random decision, publish extra events, or hit an existing reservation's primary key. Replenishment logs can repeat, too. Reliable delivery isn't the same as exactly-once processing.

Let's follow the journey end to end. This diagram shows one possible timeline: the HTTP response and post-commit deliveries can race, and replenishment and status delivery can happen in either order.

```mermaid
sequenceDiagram
    participant Client
    participant API as Orders API
    participant ODB as Orders DB
    participant Work as inventory-work topic
    participant Inventory
    participant IDB as Inventory DB
    participant Stock as Replenishment handler
    participant Status as order-status topic

    Client->>API: POST /orders
    API->>ODB: Save Created order and outbox event
    API->>ODB: Commit transaction
    API-->>Client: 201 Created
    ODB-->>Work: CAP delivers OrderSubmitted after commit
    Work->>Inventory: OrderSubmitted
    Inventory->>IDB: Begin transaction
    alt Any item quantity > 10
        Inventory->>IDB: Store OrderRejected in outbox
    else Stock simulated as available
        Inventory->>IDB: Save reservations and OrderFulfilled in outbox
    else Stock simulated as unavailable
        Inventory->>IDB: Store replenishment request and OrderAwaitingStock in outbox
    end
    Inventory->>IDB: Commit transaction
    opt Stock simulated as unavailable
        IDB-->>Work: CAP delivers StockReplenishmentRequested
        Work->>Stock: StockReplenishmentRequested
        Stock->>Stock: Log simulated stock order
    end
    IDB-->>Status: CAP delivers outcome after commit
    Status->>API: Inventory outcome
    API->>ODB: Update if transition is allowed
    Client->>API: GET /orders/{orderId}
    API-->>Client: Current order status
```

### Save the order. Don't lose the event.

The API has two jobs: accept an order and let the client check its progress. Separate Minimal API features handle creation and lookup.

Before saving, FluentValidation checks for a customer ID, 1–50 distinct lines, SKUs in the format `ITEM-` plus six ASCII digits, and quantities from 1 to 100. Invalid input returns a validation problem; an unknown order returns `404` on lookup.

Here's the interesting bit: the order and outgoing event share one transaction.

```csharp
await using var transaction = await db.Database.BeginTransactionAsync(
    publisher, cancellationToken: cancellationToken);
db.Orders.Add(order);
await db.SaveChangesAsync(cancellationToken);
var message = new OrderSubmitted(Guid.NewGuid(), order.Id,
    order.Lines.Select(x => new OrderItem(x.Sku, x.Quantity)).ToArray());
await publisher.PublishAsync(OrderEventNames.Submitted, message, cancellationToken: cancellationToken);
await transaction.CommitAsync(cancellationToken);
```

Committing makes both the order and CAP's outbox record durable together. The event gets its own ID, separate from the order ID. The SQL Server EF Core provider generates the order's sequential GUID on the client.

**`201 Created` means accepted, not fulfilled.** The response includes a location to check the order; Inventory may still be processing it.

**A small naming detail:** the shared contracts live in a `V1` namespace, but their CAP names match the simple .NET type names: `OrderSubmitted`, `OrderAwaitingStock`, `OrderFulfilled`, and `OrderRejected`. CAP's custom producer mapping depends on that match. Renaming a contract type changes its wire name; neither the namespace nor a subscription's `.v1` suffix automatically versions the event name.

### Two topics, no crossed wires

Think of the topics as two lanes: `inventory-work` carries work into Inventory, and `order-status` carries results back to the API. The internal replenishment request also travels on `inventory-work`, but a separate `stock-ordering` group receives it.

The configuration has one easy-to-miss detail: each host sets `TopicPath` to its **incoming** topic, then uses custom producers for events headed elsewhere.

```csharp
// Orders API: listen for inventory outcomes and publish submissions.
bus.TopicPath = "order-status";
bus.ConfigureCustomProducer<OrderSubmitted>(producer => producer.UseTopic("inventory-work"));

// Inventory service: listen for submissions and publish outcomes.
bus.TopicPath = "inventory-work";
bus.ConfigureCustomProducer<OrderFulfilled>(producer => producer.UseTopic("order-status"));
bus.ConfigureCustomProducer<OrderRejected>(producer => producer.UseTopic("order-status"));
bus.ConfigureCustomProducer<OrderAwaitingStock>(producer => producer.UseTopic("order-status"));
```

These snippets come from **two separate service configurations**. Changing the route doesn't change the outbox behavior: CAP still records the message and delivers it after commit.

Without a matching custom producer, CAP sends to the host's `TopicPath`. That's exactly what the internal replenishment event needs. For a different topic, add an explicit mapping.

### Groups decide who gets a copy

CAP sets the Service Bus message Subject to the event name. The emulator's pre-created subscription rules use that Subject to route each event to the right audience:

| Topic | Subscription | Matching events |
|---|---|---|
| `inventory-work` | `orders-inventory-service.v1` | `OrderSubmitted` |
| `inventory-work` | `stock-ordering.v1` | `StockReplenishmentRequested` |
| `order-status` | `orders-api.v1` | `OrderAwaitingStock`, `OrderFulfilled`, `OrderRejected` |

The broker picks the subscription; CAP picks the handler inside the receiving service. The separate group gives replenishment its own delivery path, so it doesn't compete with the order-submission consumer.

**Who creates the subscriptions?** Our emulator configuration does. With `AutoProvision = false`, CAP does not create or update the rules.

## EF Core handles data. DbUp handles the schema.

Let's keep the responsibilities simple: EF Core reads and writes application data; DbUp applies ordered SQL scripts before the services start.

| Runner | What it creates |
|---|---|
| `Orders.Migrations` | The `orders` schema and order tables in `Orders` |
| `Inventory.Migrations` | The `inventory` schema and reservation table in `Inventory` |

Each database keeps its own `dbo.SchemaVersions` journal. DbUp applies each new script in its own transaction, makes a note of it, and skips it on later runs.

Both console projects delegate to the shared runner in `Migrations.Common`. Compose supplies environment configuration: a password-free connection string and a separate `Migrations__SqlPassword`. The runner combines them with `SqlConnectionStringBuilder`; the application services never run DbUp themselves.

The demo tables keep primary and foreign keys but leave out check and default constraints. The services supply status and timestamps, while application validation and processing enforce the business rules.

**Already ran a script?** Editing it won't make DbUp run it again: the journal tracks applied scripts, not their contents. For example, neither service's creation scripts now include application-level processed-event tables, but existing databases may still have them. Use fresh demo databases or plan an explicit migration, and review existing data before dropping anything. CAP's own received-message tables are separate and still needed.

## Bring the event flow to life

Ready to try it? Compose runs the whole demo: SQL Server, both migration runners, the Service Bus emulator, the Orders API, and Inventory. The application images use multi-stage .NET 10 builds and run as non-root users.

### One command starts the stack

1. Copy `deploy\.env.example` to `deploy\.env`.
2. Review and accept the SQL Server and Service Bus emulator license terms, then set `ACCEPT_EULA=Y`.
3. Set a strong, development-only `MSSQL_SA_PASSWORD` in `deploy\.env`. Keep the file untracked.
4. From the repository root, build and start the stack:

```powershell
podman compose --env-file deploy\.env -f deploy\compose.yaml up --build -d
```

Using Docker? Replace `podman compose` with `docker compose`.

The migration containers wait for SQL Server's health check, apply their scripts, and exit. Each application waits for its migration runner to finish successfully. The emulator checks its own SQL dependency; Compose waits for its container to start, not for broker readiness. CAP can log transient connection errors while the broker initializes.

The command runs in the background, so let's check how everything is doing:

```powershell
podman compose --env-file deploy\.env -f deploy\compose.yaml ps -a
podman compose --env-file deploy\.env -f deploy\compose.yaml logs orders-migrations inventory-migrations orders-api inventory-service
```

Look for exit code **`0` from both migration containers**. Then check emulator readiness at `http://localhost:5300/health` and the API's OpenAPI document at `http://localhost:5187/openapi/v1.json`. These URLs use the default ports from `deploy\.env.example`.

The emulator loads both topics, their subscriptions, and correlation rules from our configuration. Subscription names include CAP's default `.v1` group suffix and must match the service group settings.

### Connections are already wired

There's no need to set up connection strings by hand for the containers. Compose supplies them:

- The API connects to `Orders` and Inventory connects to `Inventory`, both through `sqlserver:1433` on the Compose network.
- SQL connections trust the local SQL Server certificate. Compose supplies `MSSQL_SA_PASSWORD` separately as `Database__SqlPassword`; each host combines it with its connection string using `SqlConnectionStringBuilder`.
- Both hosts connect to `servicebus-emulator` with its development-only shared access key and `UseDevelopmentEmulator=true`.
- The API is exposed on `ORDERS_API_HOST_PORT`, defaulting to `5187`. Inventory is a background consumer and needs no public port.
- Both hosts run in Development. No User Secrets setup is needed for the containerized demo.

**A quick security note:** the SQL password is supplied at runtime, not baked into the images. Keep `deploy\.env` untracked and don't reuse the emulator key outside development.

When you're finished, `podman compose --env-file deploy\.env -f deploy\compose.yaml stop` stops the stack without removing containers. Be careful with `down`: it removes containers, SQL Server has no persistent volume in this demo, and emulator messages aren't durable.

### Send an order and follow the trail

With both services running, open [`orders-api.http`](../orders-api.http) in your IDE's HTTP client:

- Set `baseUrl` to `http://127.0.0.1:5187` in your HTTP client environment.
- Run the included **Valid order** POST request. It submits one item with quantity `2`.
- Set `orderId` in your HTTP client environment to the ID returned by the POST, then run the included **Get order** request to check its status.

Seeing `Created` at first is normal: the API has accepted the order, but the asynchronous work may not have finished. Repeat the GET to see the outcome.

Try these paths to see the different messages in action:

| Try this | What to watch |
|---|---|
| Submit quantity `2` | Random availability produces `Fulfilled` or `AwaitingStock`. Submit new orders to explore both branches. |
| Get `AwaitingStock` | Look in the Inventory logs for the internal replenishment request; the order stays waiting. |
| Submit quantity `11` | Inventory rejects the order asynchronously; the API exposes the rejection reason. |

Repeating the POST creates a **new order**; there is no client idempotency key. Redelivering an existing `OrderSubmitted` event is different, but the demo does not deduplicate that either.

## Where to go from here

That's our order's journey! Along the way, we've seen CAP bring transactions, topic routing, consumer groups, and asynchronous status updates together.

We kept the order domain playful and small: stock availability is random, and replenishment just writes a log. The containerized demo has been exercised through all three outcomes and the internal replenishment event, making it a handy place to experiment.

There is plenty more to explore before taking these ideas into production. The API is anonymous, the emulator is for development, and request and Inventory consumer deduplication are out of scope. Automated tests, rollback and failure-path checks, and concurrency verification are also left for another day.

## Keep exploring: references

- [DotNetCore.CAP documentation](https://cap.dotnetcore.xyz/)
- [Azure Service Bus emulator overview](https://learn.microsoft.com/azure/service-bus-messaging/overview-emulator)
- [DbUp documentation](https://dbup.readthedocs.io/)
