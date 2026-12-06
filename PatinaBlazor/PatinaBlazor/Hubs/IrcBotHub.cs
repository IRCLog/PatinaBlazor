using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using PatinaBlazor.Data;
using PatinaBlazor.Services;

namespace PatinaBlazor.Hubs;

public class IrcBotHub : Hub
{
    private readonly IIrcEventService _ircEventService;
    private readonly IrcApiSettings _apiSettings;
    private readonly IrcBotService _botService;

    private readonly IrcChatNotifier _notifier;

    public IrcBotHub(IIrcEventService ircEventService, IOptions<IrcApiSettings> apiSettings, IrcBotService botService,
        IrcChatNotifier notifier)
    {
        _ircEventService = ircEventService;
        _apiSettings = apiSettings.Value;
        _botService = botService;
        _notifier = notifier;
    }

    public override async Task OnConnectedAsync()
    {
        var httpContext = Context.GetHttpContext();

        string? apiKey = httpContext?.Request.Headers["X-Api-Key"].ToString();

        if (string.IsNullOrEmpty(apiKey))
            apiKey = httpContext?.Request.Query["apiKey"].ToString();

        if (string.IsNullOrEmpty(apiKey) || !_apiSettings.ApiKeys.Any(k => k.Trim() == apiKey.Trim()))
        {
            Context.Abort();
            return;
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _botService.Release(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Registers this connection as a handler for a channel. First bot becomes primary;
    /// subsequent bots are queued as standby and promoted automatically if the primary disconnects.
    /// </summary>
    public Task Register(string network, string channel)
    {
        _botService.Register(network, channel, Context.ConnectionId);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Called by a bot in response to a Ping from the heartbeat service.
    /// </summary>
    public Task Pong()
    {
        _botService.RecordPong(Context.ConnectionId);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Logs an IRC event to the database and notifies the chat UI.
    /// Returns the new event ID.
    /// </summary>
    public async Task<int> LogEvent(IrcEventRequest request)
    {
        if (request is null || !Enum.TryParse<ChatAction>(request.Action, ignoreCase: true, out var chatAction))
        {
            _notifier.LogDiagnostic(IrcChatNotifier.HubPublish, "Invalid or missing IRC action");
            throw new HubException($"Invalid action: {request?.Action}");
        }

        var ircEvent = new IrcEvent
        {
            Timestamp = request.Timestamp ?? DateTime.UtcNow,
            Action = chatAction,
            Message = request.Message,
            Target = request.Target,
            Network = request.Network,
            Channel = request.Channel,
            Sender = request.Sender,
            User = request.User
        };

        var result = await _ircEventService.LogEventAsync(ircEvent, IrcChatNotifier.HubPublish);
        return result.Id;
    }
}
