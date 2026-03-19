using CleanBusMediator.Events;
using CleanBusMediator.Observability;
using CleanBusMediator.Streaming;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace CleanBusMediator.Core
{
    public sealed class Dispatcher : IDispatcher
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<Dispatcher> _logger;

        private static readonly ConcurrentDictionary<Type, object> _commandWrappers = new();
        private static readonly ConcurrentDictionary<Type, object> _streamWrappers = new();

        private static readonly Action<ILogger, string, Exception?> _logSendStart =
            LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1, "SendStart"), "Dispatching command {CommandType}");
        private static readonly Action<ILogger, string, double, Exception?> _logSendSuccess =
            LoggerMessage.Define<string, double>(LogLevel.Debug, new EventId(2, "SendSuccess"), "Dispatched command {CommandType} in {ElapsedMs:F1}ms");
        private static readonly Action<ILogger, string, string, Exception?> _logSendFailed =
            LoggerMessage.Define<string, string>(LogLevel.Error, new EventId(3, "SendFailed"), "Command {CommandType} failed with {ExceptionType}");
        private static readonly Action<ILogger, string, int, Exception?> _logPublish =
            LoggerMessage.Define<string, int>(LogLevel.Debug, new EventId(4, "Publish"), "Publishing event {EventType} to {HandlerCount} handler(s)");
        private static readonly Action<ILogger, string, Exception?> _logStreamStart =
            LoggerMessage.Define<string>(LogLevel.Debug, new EventId(5, "StreamStart"), "Starting stream {CommandType}");

        public Dispatcher(IServiceProvider serviceProvider, ILogger<Dispatcher> logger)
        {
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<TResult> Send<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var commandType = command.GetType();

            using var activity = CleanBusDiagnostics.StartSendActivity(commandType);
            var sw = Stopwatch.GetTimestamp();

            _logSendStart(_logger, commandType.Name, null);

            using var scope = _serviceProvider.CreateScope();

            var wrapper = GetCommandWrapper<TResult>(commandType);

            try
            {
                var result = await wrapper.Handle(command, scope.ServiceProvider, cancellationToken)
                    .ConfigureAwait(false);

                var elapsedMs = (Stopwatch.GetTimestamp() - sw) * 1000.0 / Stopwatch.Frequency;
                RecordSuccess(activity, commandType, sw);
                _logSendSuccess(_logger, commandType.Name, elapsedMs, null);
                return result;
            }
            catch (Exception ex)
            {
                RecordFailure(activity, ex);
                _logSendFailed(_logger, commandType.Name, ex.GetType().Name, ex);
                throw;
            }
            finally
            {
                CleanBusDiagnostics.CommandsSent.Add(1,
                    new KeyValuePair<string, object?>("command.type", commandType.Name));
            }
        }

        public async Task Publish<TEvent>(TEvent notification, CancellationToken cancellationToken = default)
            where TEvent : IEvent
        {
            ArgumentNullException.ThrowIfNull(notification);
            var @event = notification;

            using var activity = CleanBusDiagnostics.StartPublishActivity(typeof(TEvent));

            using var scope = _serviceProvider.CreateScope();
            var sp = scope.ServiceProvider;

            var handlers = sp.GetServices<IEventHandler<TEvent>>().ToArray();
            if (handlers.Length == 0)
            {
                activity?.SetTag("cleanbus.handlers.count", 0);
                return;
            }

            var middlewares = sp.GetServices<IEventMiddleware<TEvent>>().ToArray();

            activity?.SetTag("cleanbus.handlers.count", handlers.Length);
            _logPublish(_logger, typeof(TEvent).Name, handlers.Length, null);

            foreach (var handler in handlers)
            {
                EventHandlerDelegate handlerDelegate = () => handler.Handle(@event, cancellationToken);

                for (int i = middlewares.Length - 1; i >= 0; i--)
                {
                    var mw   = middlewares[i];
                    var next = handlerDelegate;
                    handlerDelegate = () => mw.Handle(@event, next, cancellationToken);
                }

                await handlerDelegate().ConfigureAwait(false);
            }

            CleanBusDiagnostics.EventsPublished.Add(1,
                new KeyValuePair<string, object?>("event.type", typeof(TEvent).Name));
        }

        public IAsyncEnumerable<TResult> Stream<TResult>(IStreamCommand<TResult> command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            return StreamCore(command, cancellationToken);
        }

        private async IAsyncEnumerable<TResult> StreamCore<TResult>(
            IStreamCommand<TResult> command,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            using var activity = CleanBusDiagnostics.StartStreamActivity(command.GetType());
            using var scope    = _serviceProvider.CreateScope();

            _logStreamStart(_logger, command.GetType().Name, null);

            var wrapper = GetStreamWrapper<TResult>(command.GetType());

            CleanBusDiagnostics.StreamsStarted.Add(1,
                new KeyValuePair<string, object?>("stream.type", command.GetType().Name));

            await foreach (var item in wrapper
                .Handle(command, scope.ServiceProvider, cancellationToken)
                .WithCancellation(cancellationToken)
                .ConfigureAwait(false))
            {
                yield return item;
            }
        }

        private static CommandHandlerWrapper<TResult> GetCommandWrapper<TResult>(Type commandType)
        {
            return (CommandHandlerWrapper<TResult>)_commandWrappers.GetOrAdd(commandType,
                t => (object)Activator.CreateInstance(
                    typeof(CommandHandlerWrapperImpl<,>).MakeGenericType(t, typeof(TResult)))!);
        }

        private static StreamHandlerWrapper<TResult> GetStreamWrapper<TResult>(Type commandType)
        {
            return (StreamHandlerWrapper<TResult>)_streamWrappers.GetOrAdd(commandType,
                t => (object)Activator.CreateInstance(
                    typeof(StreamHandlerWrapperImpl<,>).MakeGenericType(t, typeof(TResult)))!);
        }

        private static void RecordSuccess(Activity? activity, Type commandType, long startTimestamp)
        {
            activity?.SetTag("cleanbus.outcome", "success");

            var elapsedMs = (Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency;
            CleanBusDiagnostics.CommandDuration.Record(elapsedMs,
                new KeyValuePair<string, object?>("command.type", commandType.Name),
                new KeyValuePair<string, object?>("outcome", "success"));
        }

        private static void RecordFailure(Activity? activity, Exception ex)
        {
            activity?.SetTag("cleanbus.outcome", "failure");
            activity?.SetTag("exception.type", ex.GetType().Name);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
        }
    }
}