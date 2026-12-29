// NewsFeed.cs
//
// The news of all our games: fetched from /pc/news.php (1.4; before that it
// was a list in the manifest), and how to show it. Used by the launcher
// window's News column and the tray's "news" notification.
//
// The script gives the last ten published items, newest first. unid is an
// item's id in the server's news table; posted_at is when it was published
// (UTC); game is the ManifestId of the product it is about, or null for news
// about no game in particular.

using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MartianGamesAlerts;

internal sealed record NewsItem(
    int     Unid,
    string  Title,
    string  Body,
    string? Game,
    DateTime Utc);

internal static class NewsFeed
{
    private static readonly string[] TimeFormats =
    {
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss.fff",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-ddTHH:mm:ssZ",
    };

    public static async Task<List<NewsItem>> FetchAsync(string url, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MartianGamesAlerts/1.0");
        return Parse(await http.GetStringAsync(url, ct).ConfigureAwait(false));
    }

    internal static List<NewsItem> Parse(string json)
    {
        var items = JsonSerializer.Deserialize<RawFeed>(json)?.Items
            ?? throw new JsonException("no items in the news");
        return items
            .Where(n => n != null && !string.IsNullOrEmpty(n.Title))
            .Select(n => (Raw: n!, Utc: TryParseUtc(n!.PostedAt ?? "")))
            .Where(x => x.Utc.HasValue)
            .Select(x => new NewsItem(x.Raw.Unid, x.Raw.Title!, x.Raw.Body ?? "", x.Raw.Game, x.Utc!.Value))
            .ToList();
    }

    private sealed class RawFeed
    {
        [JsonPropertyName("items")] public List<RawNews?>? Items { get; set; }
    }

    private sealed class RawNews
    {
        [JsonPropertyName("unid")]      public int     Unid     { get; set; }
        [JsonPropertyName("posted_at")] public string? PostedAt { get; set; }
        [JsonPropertyName("title")]     public string? Title    { get; set; }
        [JsonPropertyName("body")]      public string? Body     { get; set; }
        [JsonPropertyName("game")]      public string? Game     { get; set; }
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
