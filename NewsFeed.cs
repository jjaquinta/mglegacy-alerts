// NewsFeed.cs
//
// Which items of the manifest's news feed to show, and how. Used by the
// launcher window's News column and the tray's "news" notification.
//
// The feed (pc/news.json on the server) held upcoming events until 1.3;
// nobody ever posted one. An item's posted_at is now when it was published
// (UTC). One dated in the future is held back until then.

using System.Globalization;

namespace MartianGamesAlerts;

internal sealed record PostedNews(NewsItem Item, DateTime Utc);

internal static class NewsFeed
{
    // The window shows this many, newest first.
    public const int MaxShown = 20;

    private static readonly string[] TimeFormats =
    {
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss.fff",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-ddTHH:mm:ssZ",
    };

    // Published items about the given games (ManifestIds, matched without
    // regard to case) or about no game in particular, newest first.
    public static List<PostedNews> Published(
        Manifest manifest, IEnumerable<string> gameIds, DateTime nowUtc)
    {
        var ids = gameIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return manifest.News
            .Select(n => (Item: n, Utc: TryParseUtc(n.PostedAt)))
            .Where(x => x.Utc.HasValue && x.Utc.Value <= nowUtc)
            .Where(x => string.IsNullOrEmpty(x.Item.Game) || ids.Contains(x.Item.Game))
            .Select(x => new PostedNews(x.Item, x.Utc!.Value))
            .OrderByDescending(x => x.Utc)
            .ToList();
    }

    public static DateTime? TryParseUtc(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        return DateTime.TryParseExact(
                   s.Trim(),
                   TimeFormats,
                   CultureInfo.InvariantCulture,
                   DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                   out var dt)
            ? dt
            : null;
    }

    // "Fri Dec 25 · 5:20 PM — 3 hr ago"
    public static string FormatWhen(DateTime utc, DateTime nowUtc)
    {
        var local = utc.ToLocalTime();
        var date  = local.Year == nowUtc.ToLocalTime().Year
            ? local.ToString("ddd MMM d")
            : local.ToString("MMM d, yyyy");
        return $"{date} · {local:h:mm tt} — {FormatAge(nowUtc - utc)}";
    }

    private static string FormatAge(TimeSpan age)
    {
        if (age.TotalMinutes < 1)  return "just now";
        if (age.TotalMinutes < 60) return $"{(int)age.TotalMinutes} min ago";
        if (age.TotalHours   < 24) return $"{(int)age.TotalHours} hr ago";
        if (age.TotalDays    < 14) return Count((int)age.TotalDays, "day");
        if (age.TotalDays    < 60) return Count((int)(age.TotalDays / 7), "week");
        return Count((int)(age.TotalDays / 30), "month");
    }

    private static string Count(int n, string unit) =>
        n == 1 ? $"1 {unit} ago" : $"{n} {unit}s ago";
}
