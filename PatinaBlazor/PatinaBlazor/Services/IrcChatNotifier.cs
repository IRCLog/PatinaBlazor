using PatinaBlazor.Data;

namespace PatinaBlazor.Services;

public class IrcChatNotifier(ILogger<IrcChatNotifier> logger)
{
    public const string DiagnosticCategory = "IrcDiagnostics";
    public const string ChatSubscribe = "Chat subscribe";
    public const string WebPublish = "Web publish";
    public const string HubPublish = "LogEvent publish";

    public int InstanceHash => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public event Action<IrcEvent>? OnEventLogged;

    public void LogDiagnostic(string point, string? reason = null) =>
        WriteDiagnostic(point, OnEventLogged?.GetInvocationList().Length ?? 0, reason);

    private void WriteDiagnostic(string point, int subscriberCount, string? reason) =>
        logger.LogInformation(
            "{EventCategory} {Point} on process {ProcessId}, notifier {NotifierHash}, subscribers {SubscriberCount}, reason {Reason}",
            DiagnosticCategory, point, Environment.ProcessId, InstanceHash, subscriberCount, reason);

    public void Notify(IrcEvent evt, string? diagnosticPoint = null)
    {
        var subscribers = OnEventLogged?.GetInvocationList() ?? [];
        if (diagnosticPoint is not null)
            WriteDiagnostic(diagnosticPoint, subscribers.Length, subscribers.Length == 0 ? "No subscribers" : null);

        foreach (Action<IrcEvent> subscriber in subscribers)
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
