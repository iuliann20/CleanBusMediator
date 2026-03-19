using CleanBusMediator.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace CleanBusMediator.Tests.Helpers;

/// <summary>
/// Builds a real <see cref="IServiceProvider"/> pre-wired with CleanBusMediator
/// and optionally scanning an assembly for handlers.
/// </summary>
internal static class ServiceProviderHelper
{
    /// <summary>
    /// Creates a ServiceProvider scanning the given assembly (defaults to the test assembly).
    /// </summary>
    public static ServiceProvider Build(
        Assembly? assembly = null,
        Action<CleanBusMediatorConfig>? extra = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCleanBusMediator(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly ?? typeof(ServiceProviderHelper).Assembly);
            extra?.Invoke(cfg);
        });
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Creates a ServiceProvider with explicit handler registrations (no assembly scanning).
    /// </summary>
    public static ServiceProvider BuildWithHandlers(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        register(services);
        services.AddCleanBusMediator(cfg =>
        {
            // Register a dummy assembly with no handlers so the scan doesn't fail.
            // Handlers are added explicitly via the register callback.
            cfg.RegisterServicesFromAssembly(typeof(ServiceProviderHelper).Assembly);
            cfg.AllowDuplicateHandlers();
        });
        return services.BuildServiceProvider();
    }
}
