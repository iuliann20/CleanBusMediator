# CleanBusMediator

A lightweight, enterprise-grade **Command Bus / Mediator** for .NET — built for Clean Architecture and CQRS.

- Zero overhead when disabled (OpenTelemetry, logging)
- No runtime reflection in hot paths — handlers cached on first use
- Full pipeline behaviours for commands, events, and streams
- Structured logging via `Microsoft.Extensions.Logging`
- OpenTelemetry-compatible `ActivitySource` and `Meter`
- A first-class testing story with `FakeDispatcher` and `TestDispatcher`
- Targets **net6.0 · net7.0 · net8.0 · net9.0 · net10.0**

---

## Installation

```bash
dotnet add package CleanBusMediator
```

---

## Quick Setup

```csharp
// Program.cs / Startup.cs
builder.Services.AddCleanBusMediator(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(CreateOrderHandler).Assembly);
});
```

The scanner auto-discovers:
- `ICommandHandler<TCommand, TResult>`
- `IEventHandler<TEvent>`
- `IStreamCommandHandler<TCommand, TResult>`
- `ICommandExceptionHandler<TCommand, TResult>`
- `ICommandPreProcessor<TCommand>`
- `ICommandPostProcessor<TCommand, TResult>`

---

## Commands

Define a command (or a query — see below):

```csharp
public record CreateOrderCommand(Guid CustomerId, decimal Total) : ICommand<Guid>;
```

Handle it:

```csharp
public class CreateOrderHandler : ICommandHandler<CreateOrderCommand, Guid>
{
    public Task<Guid> Handle(CreateOrderCommand command, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        // ... persist order ...
        return Task.FromResult(id);
    }
}
```

Dispatch:

```csharp
var orderId = await dispatcher.Send(new CreateOrderCommand(customerId, 99.99m));
```

---

## Queries

`IQuery<TResult>` is a semantic marker identical in behaviour to `ICommand<TResult>` but signals read-intent:

```csharp
public record GetOrderQuery(Guid OrderId) : IQuery<OrderDto>;

public class GetOrderHandler : ICommandHandler<GetOrderQuery, OrderDto>
{
    public Task<OrderDto> Handle(GetOrderQuery query, CancellationToken ct)
        => _repo.FindAsync(query.OrderId, ct);
}

var dto = await dispatcher.Send(new GetOrderQuery(orderId));
```

---

## Events

```csharp
public record OrderPlaced(Guid OrderId) : IEvent;

public class SendConfirmationEmail : IEventHandler<OrderPlaced>
{
    public Task Handle(OrderPlaced notification, CancellationToken ct)
    {
        // send email ...
        return Task.CompletedTask;
    }
}

await dispatcher.Publish(new OrderPlaced(orderId));          // sequential
await dispatcher.PublishParallel(sp, new OrderPlaced(orderId)); // parallel extension
```

---

## Streaming

```csharp
public record ExportRows(int BatchSize) : IStreamCommand<Row>;

public class ExportRowsHandler : IStreamCommandHandler<ExportRows, Row>
{
    public async IAsyncEnumerable<Row> Handle(ExportRows cmd,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var row in _db.ReadRowsAsync(cmd.BatchSize, ct))
            yield return row;
    }
}

await foreach (var row in dispatcher.Stream(new ExportRows(500), ct))
    await sink.WriteAsync(row, ct);
```

---

## Pipeline Behaviours

`IDispatchBehavior<TRequest, TResponse>` works across **all** command and query types.  
Register outermost-first:

```csharp
builder.Services.AddCleanBusMediator(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(CreateOrderHandler).Assembly);
    cfg.AddBehavior(typeof(LoggingBehavior<,>));      // outermost
    cfg.AddBehavior(typeof(ValidationBehavior<,>));   // next
});
```

Implement:

```csharp
public class LoggingBehavior<TRequest, TResponse> : IDispatchBehavior<TRequest, TResponse>
{
    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _logger;

    public LoggingBehavior(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
        => _logger = logger;

    public async Task<TResponse> Handle(
        TRequest request,
        DispatchDelegate<TResponse> continuation,
        CancellationToken ct)
    {
        _logger.LogInformation("Handling {Request}", typeof(TRequest).Name);
        var response = await continuation().ConfigureAwait(false);
        _logger.LogInformation("Handled {Request}", typeof(TRequest).Name);
        return response;
    }
}
```

---

## Stream Behaviours

`IStreamDispatchBehavior<TRequest, TResponse>` mirrors dispatch behaviours for streaming:

```csharp
public class StreamLoggingBehavior<TRequest, TResponse>
    : IStreamDispatchBehavior<TRequest, TResponse>
{
    public async IAsyncEnumerable<TResponse> Handle(
        TRequest request,
        StreamDispatchDelegate<TResponse> continuation,
        [EnumeratorCancellation] CancellationToken ct)
    {
        Console.WriteLine($"Stream starting: {typeof(TRequest).Name}");
        await foreach (var item in continuation().WithCancellation(ct))
            yield return item;
        Console.WriteLine($"Stream complete: {typeof(TRequest).Name}");
    }
}

// Registration:
cfg.AddStreamBehavior(typeof(StreamLoggingBehavior<,>));
```

---

## Low-level Middleware (per-command)

For targeted cross-cutting concerns on specific command shapes, use `ICommandMiddleware<TCommand, TResult>`:

```csharp
public class AuditMiddleware<TCommand, TResult> : ICommandMiddleware<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    public async Task<TResult> Handle(TCommand command,
        CommandHandlerDelegate<TResult> next, CancellationToken ct)
    {
        // ... audit before ...
        var result = await next().ConfigureAwait(false);
        // ... audit after ...
        return result;
    }
}

cfg.AddMiddleware(typeof(AuditMiddleware<,>));
```

---

## Event Middleware

```csharp
public class EventTracingMiddleware<TEvent> : IEventMiddleware<TEvent>
    where TEvent : IEvent
{
    public async Task Handle(TEvent notification, EventHandlerDelegate next, CancellationToken ct)
    {
        using var activity = CleanBusDiagnostics.ActivitySource
            .StartActivity($"Event/{typeof(TEvent).Name}");
        await next().ConfigureAwait(false);
    }
}

cfg.AddEventMiddleware(typeof(EventTracingMiddleware<>));
```

---

## Exception Handlers

Per-command exception recovery — scanned automatically:

```csharp
public class CreateOrderExceptionHandler
    : ICommandExceptionHandler<CreateOrderCommand, Guid>
{
    public Task<Guid> Handle(CreateOrderCommand command, Exception ex, CancellationToken ct)
    {
        // compensate / log / return fallback
        return Task.FromResult(Guid.Empty);
    }
}
```

---

## Pre / Post Processors

```csharp
// Runs before the handler
public class ValidateOrderPre : ICommandPreProcessor<CreateOrderCommand>
{
    public Task Process(CreateOrderCommand command, CancellationToken ct)
    {
        if (command.Total <= 0)
            throw new ValidationException("Total must be positive.");
        return Task.CompletedTask;
    }
}

// Runs after the handler
public class PublishDomainEventPost
    : ICommandPostProcessor<CreateOrderCommand, Guid>
{
    public Task Process(CreateOrderCommand command, Guid result, CancellationToken ct)
    {
        // enqueue domain event ...
        return Task.CompletedTask;
    }
}
```

---

## Observability

### Structured Logging

`ILogger<Dispatcher>` is used internally. If your host calls `AddLogging()`, you get structured log
entries automatically. The library registers `NullLogger<>` as fallback — zero overhead when no
logging provider is configured.

```
[DBG] Dispatching command CreateOrderCommand
[DBG] Dispatched command CreateOrderCommand in 1.4ms
[ERR] Command CreateOrderCommand failed with InvalidOperationException
```

### OpenTelemetry

```csharp
// Add to your OTEL setup:
using var tracerProvider = Sdk.CreateTracerProviderBuilder()
    .AddSource(CleanBusDiagnostics.ActivitySourceName)   // "CleanBusMediator"
    .AddConsoleExporter()
    .Build();

using var meterProvider = Sdk.CreateMeterProviderBuilder()
    .AddMeter(CleanBusDiagnostics.MeterName)             // "CleanBusMediator"
    .AddConsoleExporter()
    .Build();
```

`CleanBusDiagnostics.ActivitySource` and `CleanBusDiagnostics.Meter` have zero overhead when no
listener is attached.

---

## Startup Validation

By default, registering two handlers for the same command throws at startup:

```
InvalidOperationException: Duplicate handler detected for 'ICommandHandler<CreateOrderCommand, Guid>'.
Found both 'CreateOrderHandler' and 'LegacyOrderHandler'.
```

Opt out when intentional:

```csharp
cfg.AllowDuplicateHandlers();
```

---

## Configuration Reference

| Extension method | Purpose |
|---|---|
| `cfg.RegisterServicesFromAssembly(asm)` | Auto-discover handlers in assembly |
| `cfg.AddBehavior(typeof(MyBehavior<,>))` | Add `IDispatchBehavior<,>` (outermost-first) |
| `cfg.AddStreamBehavior(typeof(MyBehavior<,>))` | Add `IStreamDispatchBehavior<,>` |
| `cfg.AddMiddleware(typeof(MyMiddleware<,>))` | Add `ICommandMiddleware<,>` |
| `cfg.AddEventMiddleware(typeof(MyMiddleware<>))` | Add `IEventMiddleware<>` |
| `cfg.WithHandlerLifetime(ServiceLifetime.Scoped)` | Override handler DI lifetime |
| `cfg.AllowDuplicateHandlers()` | Disable duplicate-handler detection |

---

## Testing

### FakeDispatcher — fluent setup for unit tests

```csharp
var fake = new FakeDispatcher();

// Setup responses
fake.Setup<CreateOrderCommand, Guid>(cmd => Guid.NewGuid());
fake.SetupThrows<CreateOrderCommand, Guid>(new Exception("db down"));
fake.SetupStream<ExportRows, Row>(cmd => AsyncEnumerable.Empty<Row>());

// Inject and exercise the SUT
var sut = new OrderService(fake);
await sut.PlaceOrder(new OrderRequest(...));

// Assert
fake.WasSent<CreateOrderCommand>().Should().BeTrue();
fake.SendCount<CreateOrderCommand>().Should().Be(1);
fake.LastSent<CreateOrderCommand>()!.CustomerId.Should().Be(expectedId);
fake.WasPublished<OrderPlaced>().Should().BeTrue();
fake.Reset(); // clear all recorded calls
```

### TestDispatcher — integration testing with real handlers

```csharp
var testDispatcher = new TestDispatcher();
testDispatcher.RegisterHandler(new CreateOrderHandler(fakeRepo));

var id = await testDispatcher.Send(new CreateOrderCommand(customerId, 99.99m));
id.Should().NotBeEmpty();
```

---

## Migration from 1.0.x

| 1.0.x pattern | 1.1+ pattern |
|---|---|
| `IPipelineBehavior<,>` | `IDispatchBehavior<TRequest, TResponse>` |
| `RequestHandlerDelegate<T>` | `DispatchDelegate<TResponse>` |
| No query interface | `IQuery<TResult>` (semantic marker) |
| No stream pipeline | `IStreamDispatchBehavior<TRequest, TResponse>` |
| No structured logging | Built-in via `ILogger<Dispatcher>` |
| No OpenTelemetry | `CleanBusDiagnostics.ActivitySource` / `.Meter` |
| `FakeDispatcher { SendHandler = ... }` | `fake.Setup<TCmd, TResult>(handler)` |

---

## License

MIT — see [LICENSE](../LICENSE).
