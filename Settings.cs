// Settings.cs
//
// User-editable settings persisted to %APPDATA%\MartianGamesAlerts\settings.json.
//
// GameWatch now carries an optional ManifestId — the id used in the
// launcher manifest (which uses hyphens, e.g. "TankOff-Classic"), separate
// from the observations API's CanonicalName (which uses spaces, e.g.
// "TankOff Classic"). Games with ManifestId=null are simply not shown as
// launcher tiles.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace MartianGamesAlerts;

internal sealed class Settings
{
    public string ApiBaseUrl  { get; set; } = "https://martiangames.com";
    public string PortalUrl   { get; set; } = "https://martiangames.com/portal";
    public string ManifestUrl { get; set; } = "https://martiangames.com/pc/manifest.json";
    public string NewsUrl     { get; set; } = "https://martiangames.com/pc/news.php";

    // Empty means "use the platform default" — see GetInstallRoot().
    public string InstallRoot { get; set; } = "";

    public int PollIntervalSeconds      { get; set; } = 120;
    public int InactiveThresholdMinutes { get; set; } = 10;
    public int RecentThresholdMinutes   { get; set; } = 5;
    public int AlertCooldownMinutes     { get; set; } = 30;

    public List<GameWatch> Games { get; set; } = new();

    // The posted_at of the newest news item the tray has dealt with, so each
    // is announced once. Null until the first check, which announces nothing.
    public DateTime? LastNewsUtc { get; set; }

    // Bumped when the default game list changes; MigrateGames brings older
    // settings files up to date. 0 = written before this field existed.
    public int GamesVersion { get; set; }

    private const int CurrentGamesVersion = 2;

    [JsonIgnore]
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string GetPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MartianGamesAlerts", "settings.json");

    // Resolves InstallRoot: user-configured value if set, else default of
    // %LOCALAPPDATA%\MartianGames\Games\ .
    public string GetInstallRoot()
    {
        if (!string.IsNullOrWhiteSpace(InstallRoot))
            return InstallRoot;
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MartianGames", "Games");
    }

    public static Settings LoadOrCreate()
    {
        var path = GetPath();
        if (File.Exists(path))
        {
            try
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<Settings>(json, JsonOpts);
                if (loaded != null)
                {
                    // Backfill ManifestId for existing users whose settings
                    // file was written before we added the field.
                    MigrateManifestIds(loaded.Games);
                    if (MigrateGames(loaded))
                        loaded.Save();
                    return loaded;
                }
            }
            catch (Exception ex)
            {
                try { File.Move(path, path + ".broken-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss")); } catch { }
                Console.Error.WriteLine($"Failed to load settings: {ex.Message}");
            }
        }

        var fresh = CreateDefault();
        fresh.Save();
        return fresh;
    }

    // Called from the poll and news tasks as well as the UI.
    private static readonly object SaveLock = new();

    public void Save()
    {
        lock (SaveLock)
        {
            var path = GetPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var json = JsonSerializer.Serialize(this, JsonOpts);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }
    }

    // Fills in ManifestId on any game where CanonicalName matches a known
    // default. Idempotent: games that already have a value are untouched,
    // and games whose CanonicalName isn't in the default list stay null.
    private static void MigrateManifestIds(List<GameWatch> games)
    {
        var canonical2manifest = CreateDefault().Games
            .Where(g => !string.IsNullOrEmpty(g.CanonicalName) && !string.IsNullOrEmpty(g.ManifestId))
            .ToDictionary(g => g.CanonicalName, g => g.ManifestId!, StringComparer.OrdinalIgnoreCase);

        foreach (var g in games)
        {
            if (!string.IsNullOrEmpty(g.ManifestId)) continue;
            if (string.IsNullOrEmpty(g.CanonicalName)) continue;
            if (canonical2manifest.TryGetValue(g.CanonicalName, out var manifestId))
                g.ManifestId = manifestId;
        }
    }

    // Games version 2 (2026-12): TankOff 2 and Air Wars 3 are distributed by
    // other means, so they leave the launcher; Tank Off Retro (the Tank Off
    // Classic beta channel, its milestone builds) joins it. Returns true if
    // anything changed.
    private static readonly string[] RetiredGames = { "AirWars3", "TankOff2", "TankOff 2" };

    private static bool MigrateGames(Settings s)
    {
        if (s.GamesVersion >= CurrentGamesVersion) return false;
        s.Games.RemoveAll(g =>
            RetiredGames.Contains(g.CanonicalName, StringComparer.OrdinalIgnoreCase) ||
            RetiredGames.Contains(g.ManifestId ?? "", StringComparer.OrdinalIgnoreCase));
        foreach (var d in CreateDefault().Games)
        {
            if (!s.Games.Any(g => string.Equals(g.ManifestId, d.ManifestId, StringComparison.OrdinalIgnoreCase)))
                s.Games.Add(d);
        }
        s.GamesVersion = CurrentGamesVersion;
        return true;
    }

    private static Settings CreateDefault() => new()
    {
        GamesVersion = CurrentGamesVersion,
        Games = new List<GameWatch>
        {
            new() { CanonicalName = "MotorWars2",      DisplayName = "Motor Wars 2",     Enabled = true, ManifestId = "MotorWars2" },
            new() { CanonicalName = "AirWars2",        DisplayName = "Air Wars 2",       Enabled = true, ManifestId = "AirWars2" },
            new() { CanonicalName = "TankOff Classic", DisplayName = "Tank Off Classic", Enabled = true, ManifestId = "TankOff-Classic" },
            new() { CanonicalName = "TankOff Retro",   DisplayName = "Tank Off Retro (beta)", Enabled = true, ManifestId = "TankOff-Classic-Beta" },
        },
    };
}

internal sealed class GameWatch
{
    public string  CanonicalName { get; set; } = "";
    public string  DisplayName   { get; set; } = "";
    public bool    Enabled       { get; set; } = true;

    // Product ID in the launcher manifest. When set, this game gets a
    // tile in the launcher window. When null, it's tracked only for
    // observation alerts (or not at all).
    public string? ManifestId    { get; set; }

    public DateTime? LastObservedAt { get; set; }
    public DateTime? LastAlertedAt  { get; set; }
}
