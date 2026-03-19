namespace CleanBusMediator.Streaming
{
    /// <summary>
    /// Represents the next step in a streaming dispatch pipeline —
    /// either the next behavior or the final stream handler.
    /// </summary>
    /// <typeparam name="TResponse">The item type yielded by the stream.</typeparam>
    public delegate IAsyncEnumerable<TResponse> StreamDispatchDelegate<TResponse>();

    /// <summary>
    /// Defines a dispatch behavior that wraps streaming command handling in a composable pipeline.
    /// Behaviors execute in registration order (first registered = outermost wrapper).
    /// Use behaviors for cross-cutting concerns: logging, authorization, rate limiting.
    /// </summary>
    /// <typeparam name="TRequest">The stream command type.</typeparam>
    /// <typeparam name="TResponse">The item type yielded by the stream.</typeparam>
    /// <example>
    /// <code>
    /// public class LoggingStreamBehavior&lt;TRequest, TResponse&gt; : IStreamDispatchBehavior&lt;TRequest, TResponse&gt;
    /// {
    ///     public IAsyncEnumerable&lt;TResponse&gt; Handle(TRequest request, StreamDispatchDelegate&lt;TResponse&gt; continuation, CancellationToken ct)
    ///     {
    ///         _logger.LogInformation("Starting stream {Request}", typeof(TRequest).Name);
    ///         return continuation();
    ///     }
    /// }
    /// </code>
    /// </example>
    public interface IStreamDispatchBehavior<in TRequest, TResponse>
    {
        /// <summary>
        /// Handles the stream request by executing pipeline logic and invoking the next step.
        /// </summary>
        /// <param name="request">The incoming stream command.</param>
        /// <param name="continuation">Delegate to invoke the next behavior or the final stream handler.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        IAsyncEnumerable<TResponse> Handle(TRequest request, StreamDispatchDelegate<TResponse> continuation, CancellationToken cancellationToken);
    }
}
