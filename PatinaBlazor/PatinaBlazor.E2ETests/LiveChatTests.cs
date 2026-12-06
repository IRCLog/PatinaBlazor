using System.Text.RegularExpressions;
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

        await PublishAsync(older, network.ToUpperInvariant(), "visible in both tabs", "#LIVE ");
        foreach (var tab in new[] { older, newer })
            await Assertions.Expect(tab.Locator("#chatArea")).ToContainTextAsync("visible in both tabs");

        await PublishAsync(older, network, "hidden on the selected channel", "#other");
        await PublishAsync(older, network + "-other", "hidden on the selected network");

        await newer.Locator(".mirc-input").FillAsync("visible from the web");
        await newer.Locator(".mirc-input").PressAsync("Enter");
        await Assertions.Expect(older.Locator("#chatArea")).ToContainTextAsync("visible from the web");

        var stats = await context.NewPageAsync();
        await stats.GotoAsync($"{fixture.BaseUrl}/chat/stats");
        var current = stats.GetByText("Current process ID", new() { Exact = false });
        await Assertions.Expect(current).ToBeVisibleAsync();
        var identity = (await current.InnerTextAsync()).Split(' ');
        var refresh = stats.GetByRole(AriaRole.Button, new() { Name = "Refresh diagnostics" });
        var rows = stats.GetByRole(AriaRole.Row);

        // The SQL sink batches writes, so refresh until the publication rows are available.
        await Assertions.Expect(refresh).ToBeEnabledAsync();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        var webRow = rows.Filter(new() { HasText = "Web publish" });
        while (await webRow.CountAsync() == 0 && DateTime.UtcNow < deadline)
        {
            await refresh.ClickAsync();
            await Assertions.Expect(refresh).ToBeEnabledAsync();
            await Task.Delay(250);
        }

        foreach (var point in new[] { "Chat subscribe", "LogEvent publish", "Web publish" })
        {
            var latest = rows.Filter(new() { HasText = point }).First.GetByRole(AriaRole.Cell);
            await Assertions.Expect(latest.Nth(2)).ToHaveTextAsync(identity[3]);
            await Assertions.Expect(latest.Nth(3)).ToHaveTextAsync(identity[^1]);
            await Assertions.Expect(latest.Nth(4)).ToHaveTextAsync("2");
        }

        var received = rows.Filter(new() { HasText = "Chat receive" });
        var accepted = received.Filter(new() { HasTextRegex = new Regex(Regex.Escape(network.ToUpperInvariant())) }).First;
        var acceptedCells = accepted.GetByRole(AriaRole.Cell);
        await Assertions.Expect(acceptedCells.Nth(5)).ToHaveTextAsync(new Regex(@"^[1-9]\d*$"));
        await Assertions.Expect(acceptedCells.Nth(6)).ToHaveTextAsync("MESSAGE");
        await Assertions.Expect(acceptedCells.Nth(7)).ToHaveTextAsync($"{network.ToUpperInvariant()} / #LIVE");
        await Assertions.Expect(acceptedCells.Nth(8)).ToContainTextAsync("Utc");
        await Assertions.Expect(acceptedCells.Nth(9)).ToHaveTextAsync($"{network} / #live");
        await Assertions.Expect(acceptedCells.Nth(10)).ToHaveTextAsync("True");

        foreach (var reason in new[] { "Channel does not match selection", "Network does not match selection" })
        {
            var rejected = received.Filter(new() { HasText = reason }).First.GetByRole(AriaRole.Cell);
            await Assertions.Expect(rejected.Nth(10)).ToHaveTextAsync("False");
        }

        await older.GotoAsync(fixture.BaseUrl);
        await PublishAsync(older, network, "visible after older tab leaves");
        await Assertions.Expect(newer.Locator("#chatArea")).ToContainTextAsync("visible after older tab leaves");

        var toggle = stats.Locator(".mud-switch input[type=checkbox]");
        await Assertions.Expect(toggle).ToBeCheckedAsync();
        await toggle.UncheckAsync();
        await Assertions.Expect(toggle).Not.ToBeCheckedAsync();

        await PublishAsync(older, network, "visible with diagnostics off");
        await Assertions.Expect(newer.Locator("#chatArea")).ToContainTextAsync("visible with diagnostics off");

        // The same process-wide setting is reflected when a new stats circuit opens.
        await stats.ReloadAsync();
        await Assertions.Expect(toggle).Not.ToBeCheckedAsync();
        await Assertions.Expect(refresh).ToBeEnabledAsync();

        var purge = stats.GetByRole(AriaRole.Button, new() { Name = "Purge diagnostics" });
        var confirmPurge = stats.GetByRole(AriaRole.Button, new() { Name = "Confirm purge" });
        await purge.ClickAsync();
        await Assertions.Expect(confirmPurge).ToBeVisibleAsync();
        await stats.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await Assertions.Expect(confirmPurge).ToHaveCountAsync(0);
        await Assertions.Expect(webRow.First).ToBeVisibleAsync();

        await purge.ClickAsync();
        await confirmPurge.ClickAsync();
        await Assertions.Expect(stats.GetByText("No IRC diagnostic entries yet.")).ToBeVisibleAsync();
        await Assertions.Expect(toggle).Not.ToBeCheckedAsync();

        await toggle.CheckAsync();
        await Assertions.Expect(toggle).ToBeCheckedAsync();
    }

    private static Task PublishAsync(IPage page, string network, string message, string channel = "#live") =>
        page.EvaluateAsync("""
            ([network, message, channel]) => new Promise((resolve, reject) => {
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
                                arguments: [{ network, channel, action: 'MESSAGE', message }]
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
            """, new[] { network, message, channel });
}
