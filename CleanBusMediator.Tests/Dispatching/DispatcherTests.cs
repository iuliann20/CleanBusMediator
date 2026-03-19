using CleanBusMediator.Core;
using CleanBusMediator.Tests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CleanBusMediator.Tests.Dispatching;

public class DispatcherTests
{
    // ─────────────────────────────────────────────
    //  Happy path — Send
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Send_EchoCommand_ReturnsEchoedText()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var result = await dispatcher.Send(new EchoCommand("hello"));

        result.Should().Be("hello");
    }

    [Fact]
    public async Task Send_AddCommand_ReturnsSumOfOperands()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var result = await dispatcher.Send(new AddCommand(3, 7));

        result.Should().Be(10);
    }

    [Fact]
    public async Task Send_QuerySample_ReturnsFormattedResult()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var result = await dispatcher.Send(new QuerySample(42));

        result.Should().Be("item-42");
    }

    // ─────────────────────────────────────────────
    //  Null guard
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Send_NullCommand_ThrowsArgumentNullException()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var act = () => dispatcher.Send<string>(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    // ─────────────────────────────────────────────
    //  Missing handler
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Send_NoHandlerRegistered_ThrowsInvalidOperation()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // Register a dummy assembly that has handlers, but we explicitly do NOT register UnknownCommand
        services.AddCleanBusMediator(cfg =>
            cfg.RegisterServicesFromAssembly(typeof(DispatcherTests).Assembly));

        await using var sp = services.BuildServiceProvider();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        // UnknownCommand has no handler in any test fixture
        var act = () => dispatcher.Send(new UnknownCommand());

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*No handler registered*");
    }

    // ─────────────────────────────────────────────
    //  Exception propagation
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Send_HandlerThrows_ExceptionPropagates()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var act = () => dispatcher.Send(new FailingCommand("boom"));

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("boom");
    }

    // ─────────────────────────────────────────────
    //  ICommandExceptionHandler intercepts
    // ─────────────────────────────────────────────

    [Fact]
    public async Task Send_WithExceptionHandler_ExceptionIsIntercepted()
    {
        await using var sp = ServiceProviderHelper.Build();
        var dispatcher = sp.GetRequiredService<IDispatcher>();

        var result = await dispatcher.Send(new ExceptionHandledCommand("oops"));

        result.Should().Be("caught:intentional");
    }

    // ─────────────────────────────────────────────
    //  Dispatcher resolution from DI
    // ─────────────────────────────────────────────

    [Fact]
    public void Dispatcher_IsRegisteredAsScoped()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCleanBusMediator(cfg =>
            cfg.RegisterServicesFromAssembly(typeof(DispatcherTests).Assembly));

        var descriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IDispatcher));

        descriptor.Should().NotBeNull();
        descriptor!.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }
}

// Used for "no handler" test — intentionally has no handler registered.
public record UnknownCommand : ICommand<string>;
