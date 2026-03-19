using CleanBusMediator.Core;
using CleanBusMediator.Events;
using CleanBusMediator.Middleware;
using CleanBusMediator.PrePostProcessing;
using CleanBusMediator.Streaming;

namespace CleanBusMediator.Tests.Helpers;

// ─────────────────────────────────────────────
//  Commands & Queries
// ─────────────────────────────────────────────

public record EchoCommand(string Text) : ICommand<string>;
public record AddCommand(int A, int B) : ICommand<int>;
public record FailingCommand(string Message) : ICommand<string>;
public record ExceptionHandledCommand(string Message) : ICommand<string>;
public record QuerySample(int Id) : IQuery<string>;
public record StreamNumbersCommand(int Count) : IStreamCommand<int>;

// ─────────────────────────────────────────────
//  Handlers
// ─────────────────────────────────────────────

public class EchoCommandHandler : ICommandHandler<EchoCommand, string>
{
    public Task<string> Handle(EchoCommand command, CancellationToken ct)
        => Task.FromResult(command.Text);
}

public class AddCommandHandler : ICommandHandler<AddCommand, int>
{
    public Task<int> Handle(AddCommand command, CancellationToken ct)
        => Task.FromResult(command.A + command.B);
}

public class FailingCommandHandler : ICommandHandler<FailingCommand, string>
{
    public Task<string> Handle(FailingCommand command, CancellationToken ct)
        => throw new InvalidOperationException(command.Message);
}

public class ExceptionHandledCommandHandler : ICommandHandler<ExceptionHandledCommand, string>
{
    public Task<string> Handle(ExceptionHandledCommand command, CancellationToken ct)
        => throw new ArgumentException("intentional");
}

public class ExceptionHandledCommandExHandler : ICommandExceptionHandler<ExceptionHandledCommand, string>
{
    public Task<string> Handle(ExceptionHandledCommand command, Exception ex, CancellationToken ct)
        => Task.FromResult($"caught:{ex.Message}");
}

public class QuerySampleHandler : ICommandHandler<QuerySample, string>
{
    public Task<string> Handle(QuerySample command, CancellationToken ct)
        => Task.FromResult($"item-{command.Id}");
}

public class StreamNumbersHandler : IStreamCommandHandler<StreamNumbersCommand, int>
{
    public async IAsyncEnumerable<int> Handle(StreamNumbersCommand command,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        for (int i = 1; i <= command.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return i;
        }
    }
}

// ─────────────────────────────────────────────
//  Events
// ─────────────────────────────────────────────

public record PingEvent(string Message) : IEvent;
public record MultiHandlerEvent : IEvent;

public class PingEventHandler : IEventHandler<PingEvent>
{
    public static readonly List<string> Received = new();
    public Task Handle(PingEvent @event, CancellationToken ct)
    {
        Received.Add(@event.Message);
        return Task.CompletedTask;
    }
}

public class MultiHandlerEventHandlerA : IEventHandler<MultiHandlerEvent>
{
    public static readonly List<string> Calls = new();
    public Task Handle(MultiHandlerEvent @event, CancellationToken ct)
    {
        Calls.Add("A");
        return Task.CompletedTask;
    }
}

public class MultiHandlerEventHandlerB : IEventHandler<MultiHandlerEvent>
{
    public static readonly List<string> Calls = new();
    public Task Handle(MultiHandlerEvent @event, CancellationToken ct)
    {
        Calls.Add("B");
        return Task.CompletedTask;
    }
}

// ─────────────────────────────────────────────
//  Pipeline behaviors & middleware (ordering probes)
// ─────────────────────────────────────────────

public static class PipelineLog
{
    public static readonly List<string> Steps = new();
    public static void Clear() => Steps.Clear();
}

public class OuterBehavior<TRequest, TResponse> : IDispatchBehavior<TRequest, TResponse>
{
    public async Task<TResponse> Handle(TRequest request, DispatchDelegate<TResponse> continuation, CancellationToken ct)
    {
        PipelineLog.Steps.Add("OuterBehavior:before");
        var result = await continuation().ConfigureAwait(false);
        PipelineLog.Steps.Add("OuterBehavior:after");
        return result;
    }
}

public class InnerBehavior<TRequest, TResponse> : IDispatchBehavior<TRequest, TResponse>
{
    public async Task<TResponse> Handle(TRequest request, DispatchDelegate<TResponse> continuation, CancellationToken ct)
    {
        PipelineLog.Steps.Add("InnerBehavior:before");
        var result = await continuation().ConfigureAwait(false);
        PipelineLog.Steps.Add("InnerBehavior:after");
        return result;
    }
}

public class LoggingMiddleware<TCommand, TResult> : ICommandMiddleware<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    public async Task<TResult> Handle(TCommand command, CommandHandlerDelegate<TResult> continuation, CancellationToken ct)
    {
        PipelineLog.Steps.Add("Middleware:before");
        var result = await continuation().ConfigureAwait(false);
        PipelineLog.Steps.Add("Middleware:after");
        return result;
    }
}

public class PreProc<TCommand> : ICommandPreProcessor<TCommand>
{
    public Task Process(TCommand command, CancellationToken ct)
    {
        PipelineLog.Steps.Add("PreProcessor");
        return Task.CompletedTask;
    }
}

public class PostProc<TCommand, TResult> : ICommandPostProcessor<TCommand, TResult>
{
    public Task Process(TCommand command, TResult result, CancellationToken ct)
    {
        PipelineLog.Steps.Add("PostProcessor");
        return Task.CompletedTask;
    }
}

// Closed-type variants auto-discovered by DI scanning (EchoCommand pipeline tests)
public class EchoPreProc : ICommandPreProcessor<EchoCommand>
{
    public Task Process(EchoCommand command, CancellationToken ct)
    {
        PipelineLog.Steps.Add("PreProcessor");
        return Task.CompletedTask;
    }
}

public class EchoPostProc : ICommandPostProcessor<EchoCommand, string>
{
    public Task Process(EchoCommand command, string result, CancellationToken ct)
    {
        PipelineLog.Steps.Add("PostProcessor");
        return Task.CompletedTask;
    }
}
