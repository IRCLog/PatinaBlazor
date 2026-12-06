using PatinaBlazor.Data;

namespace PatinaBlazor.Services;

public class IrcChatNotifier(ILogger<IrcChatNotifier> logger)
{
    public event Action<IrcEvent>? OnEventLogged;

    public void Notify(IrcEvent evt)
    {
        var subscribers = OnEventLogged;
        if (subscribers is null)
            return;

        foreach (Action<IrcEvent> subscriber in subscribers.GetInvocationList())
        {
            try
            {
                subscriber(evt);
            }
            catch (ObjectDisposedException exception)
            {
                OnEventLogged -= subscriber;
                logger.LogError(exception, "Removed disposed IRC chat subscriber {Subscriber} after notification for event {IrcEventId}",
                    subscriber.Method.Name, evt.Id);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "IRC chat subscriber {Subscriber} failed to handle event {IrcEventId}",
                    subscriber.Method.Name, evt.Id);
            }
        }
    }
}
