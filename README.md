# Dev: just run
dotnet run

# Release: single self-contained .exe (~60 MB, no .NET install needed)
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true

# compressed
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
# News

The launcher's News column shows the last ten items of all games from https://martiangames.com/pc/news.php,
newest first. Once an hour the tray announces items published since its last look, about installed games
only. The items are rows of the server's `news` table (`unid`, `posted_at` in UTC, `game`, `title`,
`body`); one dated in the future appears at that time. `game` is a product id (the zip's name), or NULL
for news about no game in particular. The script (`php/news.php` in mglegacy-to-cs, #489) also takes
`?game=` and `?limit=`. For Tank Off, `unity/tools/deploy.py --news` in that repo posts one with a release.
Launchers before 1.4 read the `news` list of `pc/manifest.json`, which `manifest.sh` fills from the same
script.
