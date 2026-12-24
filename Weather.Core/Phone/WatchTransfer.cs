namespace Weather.Core.Phone;

/// <summary>
/// The phone's sends to the watch, in order and one batch at a time, so turning the watch off can't be overtaken by a
/// refresh still sending. Each step has a limit, because the background refresh waits for its sends, and one that
/// never finished would otherwise stop the widget, alerts and status bar updating too.
/// </summary>
public sealed class WatchSendQueue(TimeSpan limit, Action<Exception> failed)
{
    private readonly SemaphoreSlim running = new(1, 1);

    /// <summary>
    /// Runs the steps, stopping at the first that fails or takes too long. They're enumerated only once earlier
    /// batches are done, so an iterator can check then whether there's still anything to send.
    /// </summary>
    public async Task RunAsync(IEnumerable<Func<Task>> steps)
    {
        await running.WaitAsync();
        try
        {
            foreach (var step in steps)
            {
                await step().WaitAsync(limit);
            }
        }
        catch (Exception exception)
        {
            failed(exception);
        }
        finally
        {
            running.Release();
        }
    }
}

/// <summary>Where the watch keeps the parts the phone sent, by path.</summary>
public interface IWatchParts
{
    bool Has(string path);

    /// <summary>Saves a part, or removes it when <paramref name="json"/> is null.</summary>
    void Save(string path, string? json);
}

/// <summary>
/// Everything that writes to the watch's saved parts. Changes arrive as they happen, and parts sent before the watch
/// app was installed are read in later. A change that arrives during that read wins, so weather the phone has
/// just removed is never saved again.
/// </summary>
public sealed class WatchInbox
{
    private const int Attempts = 3;

    private static readonly string[] Paths = [WatchDisplay.SettingsPath, WatchDisplay.NowPath, WatchDisplay.ForecastPath];

    private readonly Lock gate = new();
    private int changes;

    /// <summary>Saves changes from the phone. A null value is a part it removed.</summary>
    public void Receive(IWatchParts parts, IEnumerable<(string Path, string? Json)> received)
    {
        lock (gate)
        {
            changes++;
            foreach (var (path, json) in received)
            {
                parts.Save(path, json);
            }
        }
    }

    /// <summary>
    /// Fills in the missing parts from what <paramref name="readSent"/> says the phone has sent, and says whether it
    /// saved any. It reads again if a change arrives meanwhile, because what it read may be out of date.
    /// </summary>
    public async Task<bool> FillMissingAsync(IWatchParts parts, Func<Task<IReadOnlyDictionary<string, string>>> readSent)
    {
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            int before;
            lock (gate)
            {
                if (Paths.All(parts.Has))
                {
                    return false;
                }

                before = changes;
            }

            var sent = await readSent();
            lock (gate)
            {
                if (changes != before)
                {
                    continue;
                }

                var missing = Paths.Where(path => !parts.Has(path) && sent.ContainsKey(path)).ToList();
                missing.ForEach(path => parts.Save(path, sent[path]));
                return missing.Count > 0;
            }
        }

        // The phone is sending a lot, so the parts are arriving anyway.
        return false;
    }
}
