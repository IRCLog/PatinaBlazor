using Microsoft.Extensions.Logging.Abstractions;
using PatinaBlazor.Data;
using PatinaBlazor.Services;
using Xunit;

namespace PatinaBlazor.Tests;

public class IrcChatNotifierTests
{
    [Fact]
    public void Notify_ContinuesAfterFailuresAndRemovesOnlyDisposedSubscriber()
    {
        var notifier = new IrcChatNotifier(NullLogger<IrcChatNotifier>.Instance);
        var evt = new IrcEvent { Network = "test" };
        var disposedCalls = 0;
        var otherFailureCalls = 0;
        var received = new List<IrcEvent>();

        notifier.OnEventLogged += _ =>
        {
            disposedCalls++;
            throw new ObjectDisposedException("chat");
        };
        notifier.OnEventLogged += _ =>
        {
            otherFailureCalls++;
            throw new InvalidOperationException("subscriber failed");
        };
        notifier.OnEventLogged += received.Add;

        notifier.Notify(evt);
        notifier.Notify(evt);

        Assert.Equal(1, disposedCalls);
        Assert.Equal(2, otherFailureCalls);
        Assert.Equal(new[] { evt, evt }, received);
    }
}
