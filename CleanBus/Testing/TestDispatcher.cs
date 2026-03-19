using CleanBusMediator.Core;
using CleanBusMediator.Streaming;

namespace CleanBusMediator.Testing
{
    /// <summary>
    /// An integration-test <see cref="IDispatcher"/> where real handler instances are registered manually.
    /// Unlike <see cref="FakeDispatcher"/>, this executes the actual handler logic — ideal for
    /// testing the handler in isolation without a full DI container.
    /// </summary>
    /// <example>
    /// <code>
    /// var dispatcher = new TestDispatcher();
    /// dispatcher.RegisterHandler(new CreateUserHandler(fakeRepo));
    ///
    /// var id = await dispatcher.Send(new CreateUserCommand("Alice"));
    /// Assert.NotEqual(Guid.Empty, id);
    /// </code>
    /// </example>
    public class TestDispatcher : IDispatcher
    {
        private readonly Dictionary<Type, object> _commandHandlers = new();
        private readonly Dictionary<Type, List<object>> _eventHandlers = new();
        private readonly Dictionary<Type, object> _streamHandlers = new();

        // -----------------------------------------------------------------------
        // Registration
        // -----------------------------------------------------------------------

        /// <summary>Registers a command handler for use by <see cref="Send{TResult}"/>.</summary>
        public TestDispatcher RegisterHandler<TCommand, TResult>(ICommandHandler<TCommand, TResult> handler)
            where TCommand : ICommand<TResult>
        {
            _commandHandlers[typeof(TCommand)] = handler;
            return this;
        }

        /// <summary>
        /// Registers one or more event handlers for a specific event type.
        /// Multiple handlers can be registered per event type (Pub/Sub).
        /// </summary>
        public TestDispatcher RegisterEventHandler<TEvent>(IEventHandler<TEvent> handler)
            where TEvent : IEvent
        {
            if (!_eventHandlers.TryGetValue(typeof(TEvent), out var list))
            {
                list = new List<object>();
                _eventHandlers[typeof(TEvent)] = list;
            }
            list.Add(handler);
            return this;
        }

        /// <summary>Registers a stream command handler for use by <see cref="Stream{TResult}"/>.</summary>
        public TestDispatcher RegisterStreamHandler<TCommand, TResult>(IStreamCommandHandler<TCommand, TResult> handler)
            where TCommand : IStreamCommand<TResult>
        {
            _streamHandlers[typeof(TCommand)] = handler;
            return this;
        }

        // -----------------------------------------------------------------------
        // IDispatcher implementation
        // -----------------------------------------------------------------------

        /// <inheritdoc />
        public Task<TResult> Send<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
        {
            if (!_commandHandlers.TryGetValue(command.GetType(), out var handlerObj))
                throw new InvalidOperationException(
                    $"No handler registered in TestDispatcher for command '{command.GetType().Name}'. " +
                    $"Call RegisterHandler(...) before dispatching.");

            // Cast via the interface — no reflection needed.
            // This works because ICommandHandler<TCommand,TResult> is covariant on TCommand.
            return ((ICommandHandler<ICommand<TResult>, TResult>)handlerObj).Handle(command, cancellationToken);
        }

        /// <inheritdoc />
        public async Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
            where TEvent : IEvent
        {
            if (!_eventHandlers.TryGetValue(typeof(TEvent), out var handlers))
                return; // No handlers registered — silently ignore, same as production behavior

            foreach (var h in handlers)
                await ((IEventHandler<TEvent>)h).Handle(@event, cancellationToken);
        }

        /// <inheritdoc />
        public IAsyncEnumerable<TResult> Stream<TResult>(IStreamCommand<TResult> command, CancellationToken cancellationToken = default)
        {
            if (!_streamHandlers.TryGetValue(command.GetType(), out var handlerObj))
                throw new InvalidOperationException(
                    $"No stream handler registered in TestDispatcher for '{command.GetType().Name}'. " +
                    $"Call RegisterStreamHandler(...) before streaming.");

            return ((IStreamCommandHandler<IStreamCommand<TResult>, TResult>)handlerObj).Handle(command, cancellationToken);
        }
    }
}
