using Microsoft.Playwright;
using PatinaBlazor.Services;

namespace PatinaBlazor.E2ETests;

[Collection("E2E")]
public class LiveChatTests(WebAppFixture fixture)
{
    [Fact]
    public async Task HubEventsUpdateBothTabsAndContinueAfterOneLeaves()
    {
        await using var context = await fixture.NewContextAsync();
        var older = await context.NewPageAsync();
        await older.LoginAsync(fixture.BaseUrl, DevTestAccounts.AdminEmail, DevTestAccounts.Password);
        var network = "e2e-live-" + Guid.NewGuid().ToString("N")[..8];
        await PublishAsync(older, network, "seed event");

        await older.GotoAsync($"{fixture.BaseUrl}/chat");
        var newer = await context.NewPageAsync();
        await newer.GotoAsync($"{fixture.BaseUrl}/chat");

        foreach (var tab in new[] { older, newer })
        {
            await tab.Locator(".mirc-network-select").SelectOptionAsync(network);
            await tab.Locator(".mirc-channel-item").GetByText("#live", new() { Exact = true }).ClickAsync();
            await Assertions.Expect(tab.Locator(".mirc-input")).ToBeEnabledAsync();
        }

        await PublishAsync(older, network, "visible in both tabs");
        foreach (var tab in new[] { older, newer })
            await Assertions.Expect(tab.Locator("#chatArea")).ToContainTextAsync("visible in both tabs");

        await older.GotoAsync(fixture.BaseUrl);
        await PublishAsync(older, network, "visible after older tab leaves");
        await Assertions.Expect(newer.Locator("#chatArea")).ToContainTextAsync("visible after older tab leaves");
    }

    private static Task PublishAsync(IPage page, string network, string message) =>
        page.EvaluateAsync("""
            ([network, message]) => new Promise((resolve, reject) => {
                const separator = String.fromCharCode(30);
                const url = new URL('/hubs/ircbot?apiKey=e2e-chat-key', location.href);
                url.protocol = location.protocol === 'https:' ? 'wss:' : 'ws:';
                const socket = new WebSocket(url);
                const timeout = setTimeout(() => {
                    socket.close();
                    reject(new Error('Timed out invoking LogEvent'));
                }, 10000);
                socket.onerror = () => reject(new Error('Could not connect to IRC bot hub'));
                socket.onopen = () => socket.send(JSON.stringify({ protocol: 'json', version: 1 }) + separator);
                socket.onmessage = event => {
                    for (const frame of event.data.split(separator).filter(Boolean)) {
                        const response = JSON.parse(frame);
                        if (response.type === undefined && !response.error) {
                            socket.send(JSON.stringify({
                                type: 1,
                                invocationId: '1',
                                target: 'LogEvent',
                                arguments: [{ network, channel: '#live', action: 'MESSAGE', message }]
                            }) + separator);
                        } else if (response.type === 3 || response.error || response.type === 7) {
                            clearTimeout(timeout);
                            socket.close();
                            if (response.type === 3 && typeof response.result === 'number') resolve();
                            else reject(new Error(JSON.stringify(response)));
                        }
                    }
                };
            })
            """, new[] { network, message });
}
