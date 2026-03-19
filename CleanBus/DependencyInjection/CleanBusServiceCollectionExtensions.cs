using CleanBusMediator.Configuration;
using CleanBusMediator.Core;
using CleanBusMediator.Events;
using CleanBusMediator.Middleware;
using CleanBusMediator.PrePostProcessing;
using CleanBusMediator.Streaming;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Reflection;

namespace CleanBusMediator.DependencyInjection
{
    /// <summary>
    /// Configuration model for <see cref="CleanBusServiceCollectionExtensions.AddCleanBusMediator"/>.
    /// </summary>
    public sealed class CleanBusMediatorConfig
    {
        internal readonly HashSet<Assembly> Assemblies = new();

        /// <summary>Open-generic ICommandMiddleware&lt;,&gt; types to register.</summary>
        internal readonly List<Type> MiddlewareTypes = new();

        /// <summary>Open-generic IEventMiddleware&lt;&gt; types to register.</summary>
        internal readonly List<Type> EventMiddlewareTypes = new();

        /// <summary>Open-generic IDispatchBehavior&lt;,&gt; types to register (executed outermost-first).</summary>
        internal readonly List<Type> BehaviorTypes = new();

        /// <summary>Open-generic IStreamDispatchBehavior&lt;,&gt; types to register (executed outermost-first).</summary>
        internal readonly List<Type> StreamBehaviorTypes = new();

        /// <summary>Lifetime applied to auto-discovered handlers. Default: Transient.</summary>
        internal ServiceLifetime HandlerLifetime { get; set; } = ServiceLifetime.Transient;

        /// <summary>
        /// When <c>true</c> (default), throws at startup if more than one
        /// <see cref="ICommandHandler{TCommand,TResult}"/> is registered for the same command.
        /// Set to <c>false</c> only if you intentionally override handlers via explicit registration.
        /// </summary>
        internal bool ThrowOnDuplicateHandlers { get; set; } = true;
    }

    public static class CleanBusServiceCollectionExtensions
    {
        /// <summary>
        /// Registers CleanBusMediator services and auto-discovers handlers from the specified assemblies.
        /// </summary>
        public static IServiceCollection AddCleanBusMediator(
            this IServiceCollection services,
            Action<CleanBusMediatorConfig> configure)
        {
            ArgumentNullException.ThrowIfNull(configure);

            var config = new CleanBusMediatorConfig();
            configure(config);

            if (config.Assemblies.Count == 0)
                throw new InvalidOperationException(
                    "At least one assembly must be registered via " +
                    "'config.RegisterServicesFromAssembly(typeof(MyHandler).Assembly)'.");

            services.TryAddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
            services.TryAddScoped<IDispatcher, Dispatcher>();

            services.TryAddSingleton<ICommandPipelineBuilder, DefaultCommandPipelineBuilder>();

            RegisterHandlersAndMiddlewares(services, config);

            return services;
        }

        private static void RegisterHandlersAndMiddlewares(
            IServiceCollection services,
            CleanBusMediatorConfig config)
        {
            foreach (var assembly in config.Assemblies)
            {
                // Command handlers — duplicates are checked below
                RegisterImplementations(services, assembly, typeof(ICommandHandler<,>), config.HandlerLifetime,
                    allowMultiple: false, throwOnDuplicate: config.ThrowOnDuplicateHandlers);

                // Event handlers — intentionally allow multiple per event type
                RegisterImplementations(services, assembly, typeof(IEventHandler<>), config.HandlerLifetime,
                    allowMultiple: true, throwOnDuplicate: false);

                // Stream command handlers — one per command type
                RegisterImplementations(services, assembly, typeof(IStreamCommandHandler<,>), config.HandlerLifetime,
                    allowMultiple: false, throwOnDuplicate: config.ThrowOnDuplicateHandlers);

                // Pre/post processors — allow multiple
                RegisterImplementations(services, assembly, typeof(ICommandPreProcessor<>), config.HandlerLifetime,
                    allowMultiple: true, throwOnDuplicate: false);

                RegisterImplementations(services, assembly, typeof(ICommandPostProcessor<,>), config.HandlerLifetime,
                    allowMultiple: true, throwOnDuplicate: false);

                // Exception handlers — one per (command, result) pair
                RegisterImplementations(services, assembly, typeof(ICommandExceptionHandler<,>), config.HandlerLifetime,
                    allowMultiple: false, throwOnDuplicate: config.ThrowOnDuplicateHandlers);
            }

            // Register ICommandMiddleware<,> open-generic types
            foreach (var middlewareType in config.MiddlewareTypes)
                services.AddTransient(typeof(ICommandMiddleware<,>), middlewareType);

            // Register IEventMiddleware<> open-generic types
            foreach (var middlewareType in config.EventMiddlewareTypes)
                services.AddTransient(typeof(IEventMiddleware<>), middlewareType);

            // Register IDispatchBehavior<,> open-generic types (ordered — first registered = outermost)
            foreach (var behaviorType in config.BehaviorTypes)
                services.AddTransient(typeof(IDispatchBehavior<,>), behaviorType);

            // Register IStreamDispatchBehavior<,> open-generic types (ordered — first registered = outermost)
            foreach (var behaviorType in config.StreamBehaviorTypes)
                services.AddTransient(typeof(IStreamDispatchBehavior<,>), behaviorType);
        }

        private static void RegisterImplementations(
            IServiceCollection services,
            Assembly assembly,
            Type serviceType,
            ServiceLifetime lifetime,
            bool allowMultiple,
            bool throwOnDuplicate)
        {
            var found = assembly.DefinedTypes
                .Where(t => !t.IsAbstract && !t.IsInterface && !t.IsGenericTypeDefinition)
                .SelectMany(t => t.GetInterfaces()
                    .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == serviceType)
                    .Select(i => new { ServiceType = i, ImplementationType = (Type)t }))
                .ToList();

            foreach (var type in found)
            {
                if (!allowMultiple && throwOnDuplicate)
                {
                    var existing = services.FirstOrDefault(d =>
                        d.ServiceType == type.ServiceType &&
                        d.ImplementationType != type.ImplementationType);

                    if (existing is not null)
                    {
                        throw new InvalidOperationException(
                            $"Duplicate handler detected for '{type.ServiceType.Name}'. " +
                            $"Found both '{existing.ImplementationType?.Name}' and '{type.ImplementationType.Name}'. " +
                            $"Each command must have exactly one handler. " +
                            $"If this is intentional, set 'config.AllowDuplicateHandlers()' in your registration.");
                    }
                }

                services.Add(new ServiceDescriptor(type.ServiceType, type.ImplementationType, lifetime));
            }
        }
    }

    /// <summary>
    /// Fluent extension methods for <see cref="CleanBusMediatorConfig"/>.
    /// </summary>
    public static class CleanBusMediatorConfigExtensions
    {
        /// <summary>Adds an assembly to scan for handlers, pre/post processors, and event handlers.</summary>
        public static CleanBusMediatorConfig RegisterServicesFromAssembly(
            this CleanBusMediatorConfig config,
            Assembly assembly)
        {
            config.Assemblies.Add(assembly);
            return config;
        }

        /// <summary>
        /// Registers an open-generic <see cref="ICommandMiddleware{TCommand,TResult}"/> type.
        /// Middlewares are applied in registration order (first registered = innermost wrapper).
        /// </summary>
        public static CleanBusMediatorConfig AddMiddleware(
            this CleanBusMediatorConfig config,
            Type middlewareType)
        {
            if (!middlewareType.IsGenericTypeDefinition)
                throw new ArgumentException(
                    $"'{middlewareType.Name}' must be an open generic type definition (e.g. typeof(MyMiddleware<,>)).",
                    nameof(middlewareType));

            var implementsMiddleware = middlewareType.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommandMiddleware<,>));

            if (!implementsMiddleware)
                throw new ArgumentException(
                    $"'{middlewareType.Name}' must implement ICommandMiddleware<TCommand, TResult>.",
                    nameof(middlewareType));

            config.MiddlewareTypes.Add(middlewareType);
            return config;
        }

        /// <summary>
        /// Registers an open-generic <see cref="IEventMiddleware{TEvent}"/> type applied to all events.
        /// </summary>
        public static CleanBusMediatorConfig AddEventMiddleware(
            this CleanBusMediatorConfig config,
            Type middlewareType)
        {
            if (!middlewareType.IsGenericTypeDefinition)
                throw new ArgumentException(
                    $"'{middlewareType.Name}' must be an open generic type definition (e.g. typeof(MyEventMiddleware<>)).",
                    nameof(middlewareType));

            var implementsMiddleware = middlewareType.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(Events.IEventMiddleware<>));

            if (!implementsMiddleware)
                throw new ArgumentException(
                    $"'{middlewareType.Name}' must implement IEventMiddleware<TEvent>.",
                    nameof(middlewareType));

            config.EventMiddlewareTypes.Add(middlewareType);
            return config;
        }

        /// <summary>
        /// Registers an open-generic <see cref="IDispatchBehavior{TRequest,TResponse}"/> type.
        /// Behaviors wrap the entire pipeline (including middleware and pre/post processors).
        /// They are applied in registration order (first registered = outermost).
        /// </summary>
        public static CleanBusMediatorConfig AddBehavior(
            this CleanBusMediatorConfig config,
            Type behaviorType)
        {
            if (!behaviorType.IsGenericTypeDefinition)
                throw new ArgumentException(
                    $"'{behaviorType.Name}' must be an open generic type definition (e.g. typeof(MyBehavior<,>)).",
                    nameof(behaviorType));

            var implementsBehavior = behaviorType.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDispatchBehavior<,>));

            if (!implementsBehavior)
                throw new ArgumentException(
                    $"'{behaviorType.Name}' must implement IDispatchBehavior<TRequest, TResponse>.",
                    nameof(behaviorType));

            config.BehaviorTypes.Add(behaviorType);
            return config;
        }

        /// <summary>
        /// Sets the DI lifetime for auto-discovered handlers. Default is <see cref="ServiceLifetime.Transient"/>.
        /// </summary>
        public static CleanBusMediatorConfig SetHandlerLifetime(
            this CleanBusMediatorConfig config,
            ServiceLifetime lifetime)
        {
            config.HandlerLifetime = lifetime;
            return config;
        }

        /// <summary>
        /// Disables the startup exception thrown when multiple handlers are registered
        /// for the same command type. Use only when you intentionally override handlers.
        /// </summary>
        public static CleanBusMediatorConfig AllowDuplicateHandlers(
            this CleanBusMediatorConfig config)
        {
            config.ThrowOnDuplicateHandlers = false;
            return config;
        }

        /// <summary>
        /// Registers an open-generic <see cref="IStreamDispatchBehavior{TRequest,TResponse}"/> type
        /// applied to all stream commands. Behaviors wrap the stream pipeline in registration order
        /// (first registered = outermost).
        /// </summary>
        public static CleanBusMediatorConfig AddStreamBehavior(
            this CleanBusMediatorConfig config,
            Type behaviorType)
        {
            if (!behaviorType.IsGenericTypeDefinition)
                throw new ArgumentException(
                    $"'{behaviorType.Name}' must be an open generic type definition (e.g. typeof(MyStreamBehavior<,>)).",
                    nameof(behaviorType));

            var implementsBehavior = behaviorType.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(Streaming.IStreamDispatchBehavior<,>));

            if (!implementsBehavior)
                throw new ArgumentException(
                    $"'{behaviorType.Name}' must implement IStreamDispatchBehavior<TRequest, TResponse>.",
                    nameof(behaviorType));

            config.StreamBehaviorTypes.Add(behaviorType);
            return config;
        }
    }
}