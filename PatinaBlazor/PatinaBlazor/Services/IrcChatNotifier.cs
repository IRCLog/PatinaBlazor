using PatinaBlazor.Data;

namespace PatinaBlazor.Services;

public class IrcChatNotifier(ILogger<IrcChatNotifier> logger)
{
    public const string DiagnosticCategory = "IrcDiagnostics";
    public const string ChatReceive = "Chat receive";
    public const string ChatSubscribe = "Chat subscribe";
    public const string WebPublish = "Web publish";
    public const string HubPublish = "LogEvent publish";

    private volatile bool _diagnosticLoggingEnabled = true;

    public bool DiagnosticLoggingEnabled
    {
        get => _diagnosticLoggingEnabled;
        set => _diagnosticLoggingEnabled = value;
    }

    public int InstanceHash => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public event Action<IrcEvent>? OnEventLogged;

    public void LogDiagnostic(string point, string? reason = null)
    {
        if (DiagnosticLoggingEnabled)
            WriteDiagnostic(point, OnEventLogged?.GetInvocationList().Length ?? 0, reason);
    }

    private void WriteDiagnostic(string point, int subscriberCount, string? reason) =>
        logger.LogInformation(
            "{EventCategory} {Point} on process {ProcessId}, notifier {NotifierHash}, subscribers {SubscriberCount}, reason {Reason}",
            DiagnosticCategory, point, Environment.ProcessId, InstanceHash, subscriberCount, reason);

    public void LogChatDelivery(IrcEvent evt, string? selectedNetwork, string? selectedChannel, bool added, string? reason)
    {
        if (!DiagnosticLoggingEnabled)
            return;

        logger.LogInformation(
            "{EventCategory} {Point} on process {ProcessId}, notifier {NotifierHash}, subscribers {SubscriberCount}. Event {IrcEventId} {Action} {Network} {Channel} at {EventTimestamp} ({TimestampKind}). Selection {SelectedNetwork} {SelectedChannel}. Added {Added}, reason {Reason}",
            DiagnosticCategory, ChatReceive, Environment.ProcessId, InstanceHash, OnEventLogged?.GetInvocationList().Length ?? 0,
            evt.Id, evt.Action.ToString(), evt.Network, evt.Channel, evt.Timestamp.ToString("O"), evt.Timestamp.Kind.ToString(),
            selectedNetwork, selectedChannel, added, reason);
    }

    public void Notify(IrcEvent evt, string? diagnosticPoint = null)
    {
        var subscribers = OnEventLogged?.GetInvocationList() ?? [];
        if (diagnosticPoint is not null && DiagnosticLoggingEnabled)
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
