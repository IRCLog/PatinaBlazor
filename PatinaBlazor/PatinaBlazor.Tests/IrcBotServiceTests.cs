using Microsoft.AspNetCore.SignalR;
using PatinaBlazor.Data;
using PatinaBlazor.Hubs;
using PatinaBlazor.Services;
using Xunit;

namespace PatinaBlazor.Tests;

public class IrcBotServiceTests
{
    private static readonly BotCommand Command = new("MESSAGE", "Ada", "hi", DateTime.UtcNow, "silzell.net", "id-1");

    [Theory]
    [InlineData("DALnet", "#thezone")]
    [InlineData("dalnet", "#THEZONE")]
    [InlineData("DALNET", "#TheZone")]
    public async Task SendCommandAsync_MatchesNetworkAndChannelCaseInsensitively(string network, string channel)
    {
        var hub = new RecordingHubContext();
        var service = new IrcBotService(hub);
        service.Register("DALnet", "#thezone", "conn-1");

        var sent = await service.SendCommandAsync(network, channel, Command);

        Assert.True(sent);
        Assert.Equal(new[] { "conn-1" }, hub.Targets);
    }

    [Fact]
    public async Task SendCommandAsync_ReturnsFalseForUnregisteredChannel()
    {
        var hub = new RecordingHubContext();
        var service = new IrcBotService(hub);
        service.Register("DALnet", "#thezone", "conn-1");

        Assert.False(await service.SendCommandAsync("DALnet", "#other", Command));
        Assert.Empty(hub.Targets);
    }

    [Fact]
    public async Task Release_PromotesStandbyRegisteredWithDifferentCasing()
    {
        var hub = new RecordingHubContext();
        var service = new IrcBotService(hub);
        service.Register("DALnet", "#thezone", "primary");
        service.Register("dalnet", "#TheZone", "standby");

        service.Release("primary");
        await service.SendCommandAsync("DALnet", "#thezone", Command);

        Assert.Equal(new[] { "standby" }, hub.Targets);
    }

    private sealed class RecordingHubContext : IHubContext<IrcBotHub>, IHubClients
    {
        public List<string> Targets { get; } = new();
        public IHubClients Clients => this;
        public IGroupManager Groups => throw new NotSupportedException();
        public IClientProxy Client(string connectionId) => new Proxy(Targets, connectionId);
        public IClientProxy All => throw new NotSupportedException();
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();
        public IClientProxy Group(string groupName) => throw new NotSupportedException();
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> e) => throw new NotSupportedException();
        public IClientProxy User(string userId) => throw new NotSupportedException();
        public IClientProxy Users(IReadOnlyList<string> userIds) => throw new NotSupportedException();
        IClientProxy IHubClients<IClientProxy>.Clients(IReadOnlyList<string> connectionIds) => throw new NotSupportedException();
        IClientProxy IHubClients<IClientProxy>.Groups(IReadOnlyList<string> groupNames) => throw new NotSupportedException();

        private sealed class Proxy(List<string> targets, string id) : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken ct = default)
            {
                targets.Add(id);
                return Task.CompletedTask;
            }
        }
    }
}
