namespace CleanBusMediator.Core
{
    /// <summary>
    /// Represents the next step in a CleanBusMediator dispatch pipeline —
    /// either the next behavior or the final handler.
    /// </summary>
    /// <typeparam name="TResponse">The response type.</typeparam>
    public delegate Task<TResponse> DispatchDelegate<TResponse>();

    /// <summary>
    /// Defines a dispatch behavior that wraps command and query handling in a composable pipeline.
    /// Behaviors execute in registration order (first registered = outermost wrapper).
    /// Use behaviors for cross-cutting concerns: logging, validation, caching, retry, metrics.
    /// </summary>
    /// <typeparam name="TRequest">The request (command or query) type.</typeparam>
    /// <typeparam name="TResponse">The response type.</typeparam>
    /// <example>
    /// <code>
    /// public class LoggingBehavior&lt;TRequest, TResponse&gt; : IDispatchBehavior&lt;TRequest, TResponse&gt;
    /// {
    ///     public async Task&lt;TResponse&gt; Handle(TRequest request, DispatchDelegate&lt;TResponse&gt; next, CancellationToken ct)
    ///     {
    ///         _logger.LogInformation("Handling {Request}", typeof(TRequest).Name);
    ///         var result = await next();
    ///         _logger.LogInformation("Handled {Request}", typeof(TRequest).Name);
    ///         return result;
    ///     }
    /// }
    /// </code>
    /// </example>
    public interface IDispatchBehavior<in TRequest, TResponse>
    {
        /// <summary>
        /// Handles the request by executing pipeline logic and invoking the next step.
        /// </summary>
        /// <param name="request">The incoming request.</param>
        /// <param name="continuation">Delegate to invoke the next behavior or final handler.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        Task<TResponse> Handle(TRequest request, DispatchDelegate<TResponse> continuation, CancellationToken cancellationToken);
    }
}
