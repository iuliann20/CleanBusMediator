namespace CleanBusMediator.Core
{
    /// <summary>
    /// Semantic marker interface for read-only queries that return a result.
    /// Functionally identical to <see cref="ICommand{TResult}"/> but communicates intent:
    /// a query should not produce side effects.
    /// </summary>
    /// <typeparam name="TResult">The type of the query result.</typeparam>
    public interface IQuery<TResult> : ICommand<TResult> { }
}
