using CleanBusMediator.Middleware;
using CleanBusMediator.PrePostProcessing;
using CleanBusMediator.Streaming;
using Microsoft.Extensions.DependencyInjection;

namespace CleanBusMediator.Core
{
    internal abstract class CommandHandlerWrapper<TResult>
    {
        public abstract Task<TResult> Handle(
            ICommand<TResult> command,
            IServiceProvider serviceProvider,
            CancellationToken cancellationToken);
    }

    internal sealed class CommandHandlerWrapperImpl<TCommand, TResult> : CommandHandlerWrapper<TResult>
        where TCommand : ICommand<TResult>
    {
        public override async Task<TResult> Handle(
            ICommand<TResult> command,
            IServiceProvider sp,
            CancellationToken ct)
        {
            var typedCommand = (TCommand)command;

            var handler = sp.GetService<ICommandHandler<TCommand, TResult>>()
                ?? throw new InvalidOperationException(
                    $"No handler registered for command '{typeof(TCommand).Name}'. " +
                    $"Ensure you called 'config.RegisterServicesFromAssembly(...)' with the assembly " +
                    $"containing your handler, or register it explicitly via " +
                    $"services.AddTransient<ICommandHandler<{typeof(TCommand).Name}, {typeof(TResult).Name}>, YourHandler>().");

            var behaviors    = sp.GetServices<IDispatchBehavior<TCommand, TResult>>().ToArray();
            var middlewares  = sp.GetServices<ICommandMiddleware<TCommand, TResult>>().ToArray();
            var preProcs     = sp.GetServices<ICommandPreProcessor<TCommand>>().ToArray();
            var postProcs    = sp.GetServices<ICommandPostProcessor<TCommand, TResult>>().ToArray();
            var exHandler    = sp.GetService<ICommandExceptionHandler<TCommand, TResult>>();

            CommandHandlerDelegate<TResult> core = async () =>
            {
                foreach (var pre in preProcs)
                    await pre.Process(typedCommand, ct);

                var result = await handler.Handle(typedCommand, ct);

                foreach (var post in postProcs)
                    await post.Process(typedCommand, result, ct);

                return result;
            };

            for (int i = middlewares.Length - 1; i >= 0; i--)
            {
                var mw   = middlewares[i];
                var next = core;
                core     = () => mw.Handle(typedCommand, next, ct);
            }

            DispatchDelegate<TResult> pipeline = () => core();
            for (int i = behaviors.Length - 1; i >= 0; i--)
            {
                var b    = behaviors[i];
                var next = pipeline;
                pipeline = () => b.Handle(typedCommand, next, ct);
            }

            try
            {
                return await pipeline();
            }
            catch (Exception ex) when (exHandler is not null)
            {
                return await exHandler.Handle(typedCommand, ex, ct);
            }
        }
    }

    internal abstract class StreamHandlerWrapper<TResult>
    {
        public abstract IAsyncEnumerable<TResult> Handle(
            IStreamCommand<TResult> command,
            IServiceProvider serviceProvider,
            CancellationToken cancellationToken);
    }

    internal sealed class StreamHandlerWrapperImpl<TCommand, TResult> : StreamHandlerWrapper<TResult>
        where TCommand : IStreamCommand<TResult>
    {
        public override IAsyncEnumerable<TResult> Handle(
            IStreamCommand<TResult> command,
            IServiceProvider sp,
            CancellationToken cancellationToken)
        {
            var handler = sp.GetService<IStreamCommandHandler<TCommand, TResult>>()
                ?? throw new InvalidOperationException(
                    $"No stream handler registered for '{typeof(TCommand).Name}'. " +
                    $"Ensure your IStreamCommandHandler<{typeof(TCommand).Name}, {typeof(TResult).Name}> " +
                    $"implementation is discoverable or registered explicitly.");

            var typedCommand = (TCommand)command;
            var behaviors = sp.GetServices<IStreamDispatchBehavior<TCommand, TResult>>().ToArray();

            StreamDispatchDelegate<TResult> pipeline = () => handler.Handle(typedCommand, cancellationToken);
            for (int i = behaviors.Length - 1; i >= 0; i--)
            {
                var b    = behaviors[i];
                var next = pipeline;
                pipeline = () => b.Handle(typedCommand, next, cancellationToken);
            }

            return pipeline();
        }
    }
}
