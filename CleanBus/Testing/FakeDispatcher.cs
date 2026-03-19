using CleanBusMediator.Core;
using CleanBusMediator.Streaming;

namespace CleanBusMediator.Testing
{
    /// <summary>
    /// A test-double <see cref="IDispatcher"/> for unit testing.
    /// Tracks all sent commands and published events, and allows per-type
    /// response configuration without needing a real DI container.
    /// </summary>
    /// <example>
    /// <code>
    /// var dispatcher = new FakeDispatcher()
    ///     .Setup&lt;CreateUserCommand, Guid&gt;(cmd => Guid.NewGuid());
    ///
    /// var result = await dispatcher.Send(new CreateUserCommand("Alice"));
    /// Assert.True(dispatcher.WasSent&lt;CreateUserCommand&gt;());
    /// </code>
    /// </example>
    public class FakeDispatcher : IDispatcher
    {
        private readonly Dictionary<Type, Func<object, CancellationToken, Task<object?>>> _sendSetups = new();
        private readonly Dictionary<Type, Func<object, CancellationToken, object>> _streamSetups = new();

        // -----------------------------------------------------------------------
        // Recorded interactions — use for assertions in tests
        // -----------------------------------------------------------------------

        /// <summary>All commands sent via <see cref="Send{TResult}"/> in order.</summary>
        public List<object> SentCommands { get; } = new();

        /// <summary>All events published via <see cref="Publish{TEvent}"/> in order.</summary>
        public List<object> PublishedEvents { get; } = new();

        // -----------------------------------------------------------------------
        // Legacy API — kept for backward compatibility
        // -----------------------------------------------------------------------

        /// <summary>
        /// Global fallback handler invoked when no typed setup matches the command.
        /// Prefer <see cref="Setup{TCommand,TResult}(Func{TCommand,TResult})"/> for clarity.
        /// </summary>
        public Func<object, object>? SendHandler { get; set; }

        /// <summary>Global fallback handler for stream commands.</summary>
        public Func<object, IAsyncEnumerable<object>>? StreamHandler { get; set; }

        // -----------------------------------------------------------------------
        // Fluent setup API
        // -----------------------------------------------------------------------

        /// <summary>Configures an async response for the given command type.</summary>
        public FakeDispatcher Setup<TCommand, TResult>(Func<TCommand, CancellationToken, Task<TResult>> handler)
            where TCommand : ICommand<TResult>
        {
            _sendSetups[typeof(TCommand)] = async (cmd, ct) => await handler((TCommand)cmd, ct);
            return this;
        }

        /// <summary>Configures a synchronous response for the given command type.</summary>
        public FakeDispatcher Setup<TCommand, TResult>(Func<TCommand, TResult> handler)
            where TCommand : ICommand<TResult>
        {
            _sendSetups[typeof(TCommand)] = (cmd, _) => Task.FromResult<object?>(handler((TCommand)cmd));
            return this;
        }

        /// <summary>Configures a fixed return value for the given command type.</summary>
        public FakeDispatcher Setup<TCommand, TResult>(TResult returnValue)
            where TCommand : ICommand<TResult>
        {
            _sendSetups[typeof(TCommand)] = (_, _) => Task.FromResult<object?>(returnValue);
            return this;
        }

        /// <summary>Configures an exception to throw when the given command type is dispatched.</summary>
        public FakeDispatcher SetupThrows<TCommand>(Exception exception)
        {
            _sendSetups[typeof(TCommand)] = (_, _) => throw exception;
            return this;
        }

        /// <summary>Configures an async stream response for the given stream command type.</summary>
        public FakeDispatcher SetupStream<TCommand, TResult>(Func<TCommand, IAsyncEnumerable<TResult>> handler)
            where TCommand : IStreamCommand<TResult>
        {
            _streamSetups[typeof(TCommand)] = (cmd, _) => handler((TCommand)cmd);
            return this;
        }

        // -----------------------------------------------------------------------
        // IDispatcher implementation
        // -----------------------------------------------------------------------

        /// <inheritdoc />
        public Task<TResult> Send<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
        {
            SentCommands.Add(command);

            if (_sendSetups.TryGetValue(command.GetType(), out var setup))
            {
                return setup(command, cancellationToken)
                    .ContinueWith(t => (TResult)t.Result!, TaskContinuationOptions.OnlyOnRanToCompletion);
            }

            if (SendHandler is not null)
                return Task.FromResult((TResult)SendHandler(command)!);

            throw new InvalidOperationException(
                $"No setup found for command '{command.GetType().Name}'. " +
                $"Configure a response via: dispatcher.Setup<{command.GetType().Name}, TResult>(...).");
        }

        /// <inheritdoc />
        public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
            where TEvent : IEvent
        {
            PublishedEvents.Add(@event!);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public IAsyncEnumerable<TResult> Stream<TResult>(IStreamCommand<TResult> command, CancellationToken cancellationToken = default)
        {
            if (_streamSetups.TryGetValue(command.GetType(), out var setup))
                return (IAsyncEnumerable<TResult>)setup(command, cancellationToken);

            if (StreamHandler is not null)
                return (IAsyncEnumerable<TResult>)StreamHandler(command);

            throw new InvalidOperationException(
                $"No stream setup found for command '{command.GetType().Name}'. " +
                $"Configure a response via: dispatcher.SetupStream<{command.GetType().Name}, TResult>(...).");
        }

        // -----------------------------------------------------------------------
        // Assertion helpers — expressive test assertions without manual inspection
        // -----------------------------------------------------------------------

        /// <summary>Returns <c>true</c> if at least one command of type <typeparamref name="TCommand"/> was sent.</summary>
        public bool WasSent<TCommand>() => SentCommands.OfType<TCommand>().Any();

        /// <summary>Returns the number of times <typeparamref name="TCommand"/> was sent.</summary>
        public int SendCount<TCommand>() => SentCommands.OfType<TCommand>().Count();

        /// <summary>Returns the last sent command of type <typeparamref name="TCommand"/>, or <c>null</c>.</summary>
        public TCommand? LastSent<TCommand>() => SentCommands.OfType<TCommand>().LastOrDefault();

        /// <summary>Returns all sent commands of type <typeparamref name="TCommand"/>.</summary>
        public IEnumerable<TCommand> AllSent<TCommand>() => SentCommands.OfType<TCommand>();

        /// <summary>Returns <c>true</c> if at least one event of type <typeparamref name="TEvent"/> was published.</summary>
        public bool WasPublished<TEvent>() => PublishedEvents.OfType<TEvent>().Any();

        /// <summary>Returns the number of times <typeparamref name="TEvent"/> was published.</summary>
        public int PublishCount<TEvent>() => PublishedEvents.OfType<TEvent>().Count();

        /// <summary>Returns the last published event of type <typeparamref name="TEvent"/>, or <c>null</c>.</summary>
        public TEvent? LastPublished<TEvent>() => PublishedEvents.OfType<TEvent>().LastOrDefault();

        /// <summary>Clears all recorded interactions. Useful for resetting state between test cases.</summary>
        public void Reset()
        {
            SentCommands.Clear();
            PublishedEvents.Clear();
        }
    }
}
