// NewsWorker.cs
//
// Fetches the manifest once an hour while the launcher sits in the tray and
// announces news published since the last look, one notification at most.
// Only news about a game that is installed here, or about no game in
// particular: the window's News column has the rest.

namespace MartianGamesAlerts;

internal sealed class NewsWorker : IDisposable
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Interval   = TimeSpan.FromHours(1);

    private readonly Settings                    _settings;
    private readonly Action<PostedNews, int>     _onNews;   // the newest, and how many are new
    private readonly CancellationTokenSource     _cts = new();

    public NewsWorker(Settings settings, Action<PostedNews, int> onNews)
    {
        _settings = settings;
        _onNews   = onNews;
    }

    public void Start() => _ = Task.Run(() => RunLoopAsync(_cts.Token));

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(FirstCheck, ct);
            while (true)
            {
                await CheckAsync(ct);
                await Task.Delay(Interval, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task CheckAsync(CancellationToken ct)
    {
        try
        {
            using var client = new ManifestClient(_settings.ManifestUrl);
            var manifest = await client.FetchAsync(ct);
            if (manifest == null) return;

            var since = _settings.LastNewsUtc;
            var now   = DateTime.UtcNow;
            var fresh = NewSince(manifest, InstallState.LoadOrCreate().Products.Keys, since, now);

            if (since == null || fresh.Count > 0)
            {
                _settings.LastNewsUtc = fresh.Count > 0 ? fresh[0].Utc : now;
                _settings.Save();
            }
            if (fresh.Count > 0) _onNews(fresh[0], fresh.Count);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            UpdateLog.Line("NEWS", $"Check failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    // Nothing on the first look (since == null): the backlog isn't news.
    internal static List<PostedNews> NewSince(
        Manifest manifest, IEnumerable<string> installedIds, DateTime? since, DateTime nowUtc) =>
        since == null
            ? new List<PostedNews>()
            : NewsFeed.Published(manifest, installedIds, nowUtc).Where(x => x.Utc > since).ToList();
}
