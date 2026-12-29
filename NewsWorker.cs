// NewsWorker.cs
//
// Fetches the news once an hour while the launcher sits in the tray and
// announces news published since the last look, one notification at most.
// Only news about a game that is installed here, or about no game in
// particular: the window's News column has the rest.

namespace MartianGamesAlerts;

internal sealed class NewsWorker : IDisposable
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Interval   = TimeSpan.FromHours(1);

    private readonly Settings                    _settings;
    private readonly Action<NewsItem, int>       _onNews;   // the newest, and how many are new
    private readonly CancellationTokenSource     _cts = new();

    public NewsWorker(Settings settings, Action<NewsItem, int> onNews)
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
            var items = await NewsFeed.FetchAsync(_settings.NewsUrl, ct);

            var since = _settings.LastNewsUtc;
            var now   = DateTime.UtcNow;
            var fresh = NewSince(items, InstallState.LoadOrCreate().Products.Keys, since);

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
    internal static List<NewsItem> NewSince(
        IEnumerable<NewsItem> items, IEnumerable<string> installedIds, DateTime? since)
    {
        var ids = installedIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return since == null
            ? new List<NewsItem>()
            : items.Where(x => x.Utc > since && (string.IsNullOrEmpty(x.Game) || ids.Contains(x.Game))).ToList();
    }
}
