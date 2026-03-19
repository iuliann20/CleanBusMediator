using CleanBusMediator.Core;

namespace CleanBusMediator.Events
{
    public delegate Task EventHandlerDelegate();

    public interface IEventMiddleware<in TEvent>
        where TEvent : IEvent
    {
        /// <summary>
        /// Executes middleware logic, invoking <paramref name="continuation"/> to call the next step.
        /// </summary>
        Task Handle(TEvent notification, EventHandlerDelegate continuation, CancellationToken cancellationToken);
    }
}
