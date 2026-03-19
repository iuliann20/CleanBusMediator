using CleanBusMediator.Middleware;

namespace CleanBusMediator.Configuration
{
    public class DefaultCommandPipelineBuilder : ICommandPipelineBuilder
    {
        private readonly IServiceProvider _serviceProvider;

        public DefaultCommandPipelineBuilder(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public IEnumerable<object> Build(Type commandType, Type resultType)
        {
            var middlewareType = typeof(ICommandMiddleware<,>).MakeGenericType(commandType, resultType);
            var collectionType = typeof(IEnumerable<>).MakeGenericType(middlewareType);
            return _serviceProvider.GetService(collectionType) as IEnumerable<object>
                ?? Enumerable.Empty<object>();
        }
    }

}
