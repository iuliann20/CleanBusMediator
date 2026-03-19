using CleanBusMediator.Core;
using CleanBusMediator.Tests.Helpers;
using CleanBusMediator.Streaming;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CleanBusMediator.Tests.Streaming;

public class StreamingTests
{
    // ─────────────────────────────────────────────
    //  Happy path — items are yielded
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Stream_Numbers_YieldsAllItems()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var results = new List<int>();
        await foreach (var item in dispatcher.Stream(new StreamNumbersCommand(5)))
            results.Add(item);

        results.Should().BeEquivalentTo(new[] { 1, 2, 3, 4, 5 }, o => o.WithStrictOrdering());
    }

    // ─────────────────────────────────────────────
    //  Empty stream — zero items
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Stream_CountZero_YieldsNoItems()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var results = new List<int>();
        await foreach (var item in dispatcher.Stream(new StreamNumbersCommand(0)))
            results.Add(item);

        results.Should().BeEmpty();
    }

    // ─────────────────────────────────────────────
    //  No handler registered — throws
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Stream_NoHandlerRegistered_ThrowsInvalidOperation()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        Func<Task> act = async () =>
        {
            await foreach (var _ in dispatcher.Stream(new UnregisteredStreamCommand()))
            {
                // consume
            }
        };

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*No stream handler*");
    }

    // ─────────────────────────────────────────────
    //  Null guard
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Stream_NullCommand_ThrowsArgumentNullException()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        Func<Task> act = async () =>
        {
            await foreach (var _ in dispatcher.Stream<int>(null!))
            {
                // consume
            }
        };

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    // ─────────────────────────────────────────────
    //  Cancellation mid-stream
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Stream_CancelledMidStream_StopsIteration()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();
        using var cts = new CancellationTokenSource();

        var results = new List<int>();
        try
        {
            await foreach (var item in dispatcher.Stream(new StreamNumbersCommand(100), cts.Token))
            {
                results.Add(item);
                if (results.Count == 3) cts.Cancel();
            }
        }
        catch (OperationCanceledException) { /* expected */ }

        results.Count.Should().BeLessThan(100);
    }

    // ─────────────────────────────────────────────
    //  Stream behavior pipeline
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Stream_WithBehavior_BehaviorWrapsStream()
    {
        StreamBehaviorLog.Steps.Clear();
        await using var sp = ServiceProviderHelper.Build(extra: cfg =>
            cfg.AddStreamBehavior(typeof(LoggingStreamBehavior<,>)));
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var results = new List<int>();
        await foreach (var item in dispatcher.Stream(new StreamNumbersCommand(3)))
            results.Add(item);

        StreamBehaviorLog.Steps.Should().ContainInOrder("stream-behavior:before", "stream-behavior:after");
        results.Should().BeEquivalentTo(new[] { 1, 2, 3 }, o => o.WithStrictOrdering());
    }
}

// ─────────────────────────────────────────────
//  Test-only types
// ─────────────────────────────────────────────

public record UnregisteredStreamCommand : IStreamCommand<int>;

public static class StreamBehaviorLog
{
    public static readonly List<string> Steps = new();
}

public class LoggingStreamBehavior<TRequest, TResponse> : IStreamDispatchBehavior<TRequest, TResponse>
{
    public IAsyncEnumerable<TResponse> Handle(TRequest request, StreamDispatchDelegate<TResponse> continuation, CancellationToken ct)
    {
        StreamBehaviorLog.Steps.Add("stream-behavior:before");
        var stream = continuation();
        StreamBehaviorLog.Steps.Add("stream-behavior:after");
        return stream;
    }
}
