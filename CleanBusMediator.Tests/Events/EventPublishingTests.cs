using CleanBusMediator.Core;
using CleanBusMediator.Events;
using CleanBusMediator.Publishing;
using CleanBusMediator.Tests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CleanBusMediator.Tests.Events;

public class EventPublishingTests
{
    // ─────────────────────────────────────────────
    //  Single handler receives event
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Publish_SingleHandler_HandlerReceivesEvent()
    {
        PingEventHandler.Received.Clear();
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        await dispatcher.Publish(new PingEvent("hello-event"));

        PingEventHandler.Received.Should().ContainSingle().Which.Should().Be("hello-event");
    }

    // ─────────────────────────────────────────────
    //  Multiple handlers all receive the event
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Publish_MultipleHandlers_AllHandlersAreCalled()
    {
        MultiHandlerEventHandlerA.Calls.Clear();
        MultiHandlerEventHandlerB.Calls.Clear();
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        await dispatcher.Publish(new MultiHandlerEvent());

        MultiHandlerEventHandlerA.Calls.Should().ContainSingle("A");
        MultiHandlerEventHandlerB.Calls.Should().ContainSingle("B");
    }

    // ─────────────────────────────────────────────
    //  No handlers — does NOT throw
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Publish_NoHandlers_CompletesWithoutThrowing()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        // NoHandlerEvent has no registered handler in the test assembly
        var act = () => dispatcher.Publish(new NoHandlerEvent());

        await act.Should().NotThrowAsync();
    }

    // ─────────────────────────────────────────────
    //  Null guard
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Publish_NullEvent_ThrowsArgumentNullException()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var act = () => dispatcher.Publish<PingEvent>(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    // ─────────────────────────────────────────────
    //  PublishParallel extension — all handlers called
    // ─────────────────────────────────────────────

    [Fact]
    public async Task PublishParallel_MultipleHandlers_AllHandlersAreCalled()
    {
        MultiHandlerEventHandlerA.Calls.Clear();
        MultiHandlerEventHandlerB.Calls.Clear();

        await using var sp = ServiceProviderHelper.Build();
        await using var scope = sp.CreateAsyncScope();
        var dispatcher = sp.GetRequiredService<CleanBusMediator.Core.IDispatcher>();

        await dispatcher.PublishParallel(sp, new MultiHandlerEvent());

        MultiHandlerEventHandlerA.Calls.Should().ContainSingle("A");
        MultiHandlerEventHandlerB.Calls.Should().ContainSingle("B");
    }

    // ─────────────────────────────────────────────
    //  Sequential publish — handlers run in order
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Publish_Sequential_HandlersRunInRegistrationOrder()
    {
        var order = new List<string>();
        await using var sp = ServiceProviderHelper.BuildWithHandlers(services =>
        {
            services.AddTransient<IEventHandler<PingEvent>>(_ => new DelegateEventHandler<PingEvent>(_ => order.Add("first")));
            services.AddTransient<IEventHandler<PingEvent>>(_ => new DelegateEventHandler<PingEvent>(_ => order.Add("second")));
        });
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        await dispatcher.Publish(new PingEvent("seq"));

        order.Should().ContainInOrder("first", "second");
    }

    // ─────────────────────────────────────────────
    //  Event middleware wraps each handler
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Publish_WithEventMiddleware_MiddlewareWrapsEachHandler()
    {
        EventMiddlewareLog.Steps.Clear();
        await using var sp = ServiceProviderHelper.Build(extra: cfg =>
            cfg.AddEventMiddleware(typeof(EventLoggingMiddleware<>)));
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        await dispatcher.Publish(new PingEvent("mw-test"));

        EventMiddlewareLog.Steps.Should().ContainInOrder("before", "after");
    }
}

// ─────────────────────────────────────────────
//  Test-only types
// ─────────────────────────────────────────────

public record NoHandlerEvent : IEvent;

// Open-generic — NOT auto-discovered (scanner skips open generics).
// Instantiated explicitly via factory registration in tests.
public class DelegateEventHandler<TEvent> : IEventHandler<TEvent>
    where TEvent : IEvent
{
    private readonly Action<TEvent> _action;
    public DelegateEventHandler(Action<TEvent> action) => _action = action;
    public Task Handle(TEvent @event, CancellationToken ct)
    {
        _action(@event);
        return Task.CompletedTask;
    }
}

public static class EventMiddlewareLog
{
    public static readonly List<string> Steps = new();
}

public class EventLoggingMiddleware<TEvent> : IEventMiddleware<TEvent>
    where TEvent : IEvent
{
    public async Task Handle(TEvent notification, EventHandlerDelegate continuation, CancellationToken ct)
    {
        EventMiddlewareLog.Steps.Add("before");
        await continuation().ConfigureAwait(false);
        EventMiddlewareLog.Steps.Add("after");
    }
}
