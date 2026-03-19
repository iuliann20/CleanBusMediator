using CleanBusMediator.Core;
using CleanBusMediator.Events;
using Microsoft.Extensions.DependencyInjection;

namespace CleanBusMediator.Publishing
{
    /// <summary>
    /// Extension methods for parallel and strategy-based event publishing.
    /// </summary>
    public static class DispatcherParallelExtensions
    {
        /// <summary>
        /// Publishes an event to all registered <see cref="IEventHandler{TEvent}"/> in parallel.
        /// All handlers start concurrently and the method awaits all completions via <see cref="Task.WhenAll"/>.
        ///
        /// <para>Unlike <see cref="IDispatcher.Publish{TEvent}"/> (sequential), this fires all handlers
        /// at the same time — useful when handlers are independent and latency matters.</para>
        ///
        /// <para><b>Error semantics:</b> If any handler throws, an <see cref="AggregateException"/>
        /// is surfaced (standard <see cref="Task.WhenAll"/> behavior). All handlers always run,
        /// regardless of failures in sibling handlers.</para>
        /// </summary>
        /// <param name="dispatcher">The dispatcher instance (unused — event resolution is done via <paramref name="serviceProvider"/>).</param>
        /// <param name="serviceProvider">The root service provider; a scope is created internally.</param>
        /// <param name="event">The event to publish.</param>
        /// <param name="cancellationToken">Cancellation token propagated to all handlers.</param>
        public static async Task PublishParallel<TEvent>(
            this IDispatcher dispatcher,
            IServiceProvider serviceProvider,
            TEvent @event,
            CancellationToken cancellationToken = default)
            where TEvent : IEvent
        {
            ArgumentNullException.ThrowIfNull(@event);
            ArgumentNullException.ThrowIfNull(serviceProvider);

            using var scope = serviceProvider.CreateScope();
            var sp = scope.ServiceProvider;

            var handlers = sp.GetServices<IEventHandler<TEvent>>().ToArray();
            if (handlers.Length == 0) return;

            // Resolve middlewares once — shared reference (read-only inside each task)
            var middlewares = sp.GetServices<IEventMiddleware<TEvent>>().ToArray();

            var tasks = handlers.Select(handler =>
            {
                // Each handler gets its own delegate chain — no shared mutable state
                EventHandlerDelegate handlerDelegate = () => handler.Handle(@event, cancellationToken);

                for (int i = middlewares.Length - 1; i >= 0; i--)
                {
                    var mw   = middlewares[i];
                    var next = handlerDelegate;
                    handlerDelegate = () => mw.Handle(@event, next, cancellationToken);
                }

                return handlerDelegate();
            });

            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
    }
}
