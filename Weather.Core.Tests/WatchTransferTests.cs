using Weather.Core.Phone;

namespace Weather.Core.Tests;

public class WatchTransferTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);

    private readonly WatchInbox inbox = new();
    private readonly Parts parts = new();

    [Fact]
    public async Task ASendThatNeverFinishesDoesntHoldUpTheNext()
    {
        var failures = new List<Exception>();
        var queue = new WatchSendQueue(TimeSpan.FromMilliseconds(50), failures.Add);
        var sent = new List<string>();

        var stuck = queue.RunAsync([() => new TaskCompletionSource().Task, () => Add(sent, "after the stuck one")]);
        var next = queue.RunAsync([() => Add(sent, "next batch")]);
        await Task.WhenAll(stuck, next).WaitAsync(Soon);

        Assert.Equal(["next batch"], sent);
        Assert.IsType<TimeoutException>(Assert.Single(failures));
    }

    [Fact]
    public async Task ABatchIsDecidedOnlyWhenItsTurnComes()
    {
        var queue = new WatchSendQueue(Soon, _ => { });
        var sent = new List<string>();
        var enabled = true;
        var first = new TaskCompletionSource();

        var turningOff = queue.RunAsync([() => first.Task]);
        var refresh = queue.RunAsync(Weather());
        enabled = false;
        first.SetResult();
        await Task.WhenAll(turningOff, refresh).WaitAsync(Soon);

        Assert.Empty(sent);

        IEnumerable<Func<Task>> Weather()
        {
            if (enabled)
            {
                yield return () => Add(sent, "weather");
            }
        }
    }

    [Fact]
    public async Task AFailedSendIsReportedAndLeavesTheQueueUsable()
    {
        var failures = new List<Exception>();
        var queue = new WatchSendQueue(Soon, failures.Add);
        var sent = new List<string>();

        await queue.RunAsync([() => throw new InvalidOperationException()]);
        await queue.RunAsync([() => Add(sent, "next")]).WaitAsync(Soon);

        Assert.Single(failures);
        Assert.Equal(["next"], sent);
    }

    [Fact]
    public async Task PartsSentBeforeTheAppWasInstalledAreFilledIn()
    {
        inbox.Receive(parts, [(WatchDisplay.NowPath, "newer reading")]);

        var found = await inbox.FillMissingAsync(parts, () => Sent((WatchDisplay.SettingsPath, "settings"), (WatchDisplay.NowPath, "reading"), ("/other", "x")));

        Assert.True(found);
        Assert.Equal("settings", parts.Saved[WatchDisplay.SettingsPath]);
        Assert.Equal("newer reading", parts.Saved[WatchDisplay.NowPath]);
        Assert.Equal(2, parts.Saved.Count);
    }

    [Fact]
    public async Task NothingIsReadWhenNothingIsMissing()
    {
        inbox.Receive(parts, [(WatchDisplay.SettingsPath, "s"), (WatchDisplay.NowPath, "n"), (WatchDisplay.ForecastPath, "f")]);

        Assert.False(await inbox.FillMissingAsync(parts, () => throw new InvalidOperationException()));
    }

    [Fact]
    public async Task WeatherRemovedWhileItsBeingReadIsntSavedAgain()
    {
        inbox.Receive(parts, [(WatchDisplay.SettingsPath, "settings"), (WatchDisplay.NowPath, "old reading")]);
        var reads = 0;

        var found = await inbox.FillMissingAsync(parts, () =>
        {
            if (reads++ > 0)
            {
                return Sent();
            }

            // The phone removes everything after this read has seen the old reading and forecast.
            var before = Sent((WatchDisplay.SettingsPath, "settings"), (WatchDisplay.NowPath, "old reading"), (WatchDisplay.ForecastPath, "old forecast"));
            inbox.Receive(parts, [(WatchDisplay.SettingsPath, null), (WatchDisplay.NowPath, null), (WatchDisplay.ForecastPath, null)]);
            return before;
        });

        Assert.False(found);
        Assert.Equal(2, reads);
        Assert.Empty(parts.Saved);
    }

    [Fact]
    public async Task ConstantChangesDontReadForever()
    {
        var reads = 0;

        var found = await inbox.FillMissingAsync(parts, () =>
        {
            reads++;
            inbox.Receive(parts, [(WatchDisplay.NowPath, $"reading {reads}")]);
            return Sent((WatchDisplay.SettingsPath, "settings"));
        });

        Assert.False(found);
        Assert.Equal(3, reads);
    }

    private static Task Add(List<string> list, string text)
    {
        list.Add(text);
        return Task.CompletedTask;
    }

    private static Task<IReadOnlyDictionary<string, string>> Sent(params (string Path, string Json)[] items) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(items.ToDictionary(item => item.Path, item => item.Json));

    private sealed class Parts : IWatchParts
    {
        public Dictionary<string, string> Saved { get; } = [];

        public bool Has(string path) => Saved.ContainsKey(path);

        public void Save(string path, string? json)
        {
            if (json is null)
            {
                Saved.Remove(path);
            }
            else
            {
                Saved[path] = json;
            }
        }
    }
}
