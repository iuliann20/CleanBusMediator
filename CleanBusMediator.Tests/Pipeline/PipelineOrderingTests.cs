using CleanBusMediator.Core;
using CleanBusMediator.Tests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CleanBusMediator.Tests.Pipeline;

public class PipelineOrderingTests
{
    // Setup: builds a provider with OuterBehavior → InnerBehavior → LoggingMiddleware → PreProc → handler → PostProc.
    private static ServiceProvider BuildFullPipeline() =>
        ServiceProviderHelper.Build(extra: cfg => cfg
            .AddBehavior(typeof(OuterBehavior<,>))
            .AddBehavior(typeof(InnerBehavior<,>))
            .AddMiddleware(typeof(LoggingMiddleware<,>)));

    // ─────────────────────────────────────────────
    //  Behaviors execute outermost-first
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Behaviors_ExecuteInRegistrationOrder_OutermostFirst()
    {
        PipelineLog.Clear();
        await using var sp = BuildFullPipeline();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        await dispatcher.Send(new EchoCommand("test"));

        // Expected onion: Outer wraps Inner wraps Middleware wraps Core
        PipelineLog.Steps.Should().ContainInOrder(
            "OuterBehavior:before",
            "InnerBehavior:before",
            "Middleware:before",
            "PreProcessor",
            "PostProcessor",
            "Middleware:after",
            "InnerBehavior:after",
            "OuterBehavior:after"
        );
    }

    // ─────────────────────────────────────────────
    //  Without behaviors — middleware runs
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Middleware_WithoutBehaviors_StillExecutes()
    {
        PipelineLog.Clear();
        await using var sp = ServiceProviderHelper.Build(extra: cfg =>
            cfg.AddMiddleware(typeof(LoggingMiddleware<,>)));
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        await dispatcher.Send(new EchoCommand("no-behaviors"));

        PipelineLog.Steps.Should().ContainInOrder("Middleware:before", "Middleware:after");
    }

    // ─────────────────────────────────────────────
    //  Pre/Post processors run inside middleware
    // ─────────────────────────────────────────────

    [Fact]
    public async Task PreAndPostProcessors_RunInsideMiddleware()
    {
        PipelineLog.Clear();
        await using var sp = ServiceProviderHelper.Build(extra: cfg =>
            cfg.AddMiddleware(typeof(LoggingMiddleware<,>)));
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        await dispatcher.Send(new EchoCommand("proc-test"));

        var middlewareBefore = PipelineLog.Steps.IndexOf("Middleware:before");
        var preProc          = PipelineLog.Steps.IndexOf("PreProcessor");
        var postProc         = PipelineLog.Steps.IndexOf("PostProcessor");
        var middlewareAfter  = PipelineLog.Steps.IndexOf("Middleware:after");

        preProc.Should().BeGreaterThan(middlewareBefore);
        postProc.Should().BeLessThan(middlewareAfter);
    }

    // ─────────────────────────────────────────────
    //  Result is correct even with full pipeline
    // ─────────────────────────────────────────────

    [Fact]
    public async Task FullPipeline_ReturnsCorrectResult()
    {
        PipelineLog.Clear();
        await using var sp = BuildFullPipeline();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var result = await dispatcher.Send(new AddCommand(5, 5));

        result.Should().Be(10);
    }

    // ─────────────────────────────────────────────
    //  Behavior can short-circuit the pipeline
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Behavior_CanShortCircuit_WithoutCallingContinuation()
    {
        await using var sp = ServiceProviderHelper.BuildWithHandlers(services =>
        {
            services.AddTransient<ICommandHandler<EchoCommand, string>, EchoCommandHandler>();
            services.AddTransient(typeof(IDispatchBehavior<,>), typeof(ShortCircuitBehavior<,>));
        });
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var result = await dispatcher.Send(new EchoCommand("ignored"));

        result.Should().Be("short-circuited");
    }
}

/// <summary>A behavior that never calls continuation — returns a constant instead.</summary>
public class ShortCircuitBehavior<TRequest, TResponse> : IDispatchBehavior<TRequest, TResponse>
{
    public Task<TResponse> Handle(TRequest request, DispatchDelegate<TResponse> continuation, CancellationToken ct)
        => Task.FromResult((TResponse)(object)"short-circuited");
}
