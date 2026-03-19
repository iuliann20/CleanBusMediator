using CleanBusMediator.Core;
using CleanBusMediator.DependencyInjection;
using CleanBusMediator.Tests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CleanBusMediator.Tests.DI;

public class RegistrationTests
{
    // ─────────────────────────────────────────────
    //  Happy path — handler auto-discovered
    // ─────────────────────────────────────────────

    [Fact]
    public void AddCleanBusMediator_AutoDiscovery_RegistersHandlers()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCleanBusMediator(cfg =>
            cfg.RegisterServicesFromAssembly(typeof(RegistrationTests).Assembly));

        var sp = services.BuildServiceProvider();

        var handler = sp.CreateScope().ServiceProvider
            .GetService<ICommandHandler<EchoCommand, string>>();

        handler.Should().NotBeNull();
    }

    // ─────────────────────────────────────────────
    //  No assembly registered — throws
    // ─────────────────────────────────────────────

    [Fact]
    public void AddCleanBusMediator_NoAssembly_ThrowsInvalidOperation()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        var act = () => services.AddCleanBusMediator(_ => { });

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*At least one assembly*");
    }

    // ─────────────────────────────────────────────
    //  Duplicate handler detection
    // ─────────────────────────────────────────────

    [Fact]
    public void AddCleanBusMediator_DuplicateHandler_ThrowsAtStartup()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // Factory-based registration → ImplementationType is null → triggers duplicate detection
        // when the assembly scan later finds EchoCommandHandler for the same service type.
        services.AddTransient<ICommandHandler<EchoCommand, string>>(_ =>
            new EchoCommandHandler());

        var act = () => services.AddCleanBusMediator(cfg =>
            cfg.RegisterServicesFromAssembly(typeof(RegistrationTests).Assembly));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Duplicate handler*");
    }

    // ─────────────────────────────────────────────
    //  AllowDuplicateHandlers suppresses duplicate error
    // ─────────────────────────────────────────────

    [Fact]
    public void AllowDuplicateHandlers_SuppressesDuplicateException()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTransient<ICommandHandler<EchoCommand, string>>(_ =>
            new EchoCommandHandler());

        var act = () => services.AddCleanBusMediator(cfg =>
            cfg.RegisterServicesFromAssembly(typeof(RegistrationTests).Assembly)
               .AllowDuplicateHandlers());

        act.Should().NotThrow();
    }

    // ─────────────────────────────────────────────
    //  AddBehavior validates type
    // ─────────────────────────────────────────────

    [Fact]
    public void AddBehavior_NonGenericDefinition_ThrowsArgumentException()
    {
        var config = new CleanBusMediatorConfig();

        // Pass a closed type instead of open generic
        var act = () => config.AddBehavior(typeof(OuterBehavior<EchoCommand, string>));

        act.Should().Throw<ArgumentException>().WithMessage("*open generic*");
    }

    // ─────────────────────────────────────────────
    //  Behavior type validation — wrong interface
    // ─────────────────────────────────────────────

    [Fact]
    public void AddBehavior_WrongInterface_ThrowsArgumentException()
    {
        var config = new CleanBusMediatorConfig();

        var act = () => config.AddBehavior(typeof(NotABehaviorType<,>));

        act.Should().Throw<ArgumentException>().WithMessage("*IDispatchBehavior*");
    }

    // ─────────────────────────────────────────────
    //  Handler lifetime — Scoped respected
    // ─────────────────────────────────────────────

    [Fact]
    public void SetHandlerLifetime_Scoped_HandlersAreRegisteredAsScoped()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCleanBusMediator(cfg =>
            cfg.RegisterServicesFromAssembly(typeof(RegistrationTests).Assembly)
               .SetHandlerLifetime(ServiceLifetime.Scoped));

        var descriptor = services.FirstOrDefault(d =>
            d.ServiceType == typeof(ICommandHandler<EchoCommand, string>));

        descriptor.Should().NotBeNull();
        descriptor!.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }
}

// A type that looks open-generic but doesn't implement IDispatchBehavior
public class NotABehaviorType<T1, T2>;
