using CleanBusMediator.Core;

namespace CleanBusMediator.Middleware
{
    public delegate Task<TResult> CommandHandlerDelegate<TResult>();

    public interface ICommandMiddleware<in TCommand, TResult>
        where TCommand : ICommand<TResult>
    {
        /// <summary>
        /// Executes middleware logic, invoking <paramref name="continuation"/> to call the next step.
        /// </summary>
        Task<TResult> Handle(TCommand command, CommandHandlerDelegate<TResult> continuation, CancellationToken cancellationToken);
    }
}
