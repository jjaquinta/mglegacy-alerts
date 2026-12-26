# Dev: just run
dotnet run

# Release: single self-contained .exe (~60 MB, no .NET install needed)
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true

# compressed
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
# News

The launcher's News column shows the `news` list of `pc/manifest.json`, newest first: items about
the games enabled in Settings and items with no `game`. Once an hour the tray announces items
published since its last look, about installed games only. The list is `pc/news.json` on the
server, which `manifest.sh` merges in (cron runs it every 5 minutes):

    [ { "posted_at": "2026-12-25 22:20:00", "title": "...", "body": "...", "game": "TankOff-Classic-Beta" } ]

`posted_at` is UTC; an item dated in the future appears at that time. `game` is a product id
(the zip's name). For Tank Off, `unity/tools/deploy.py --news` in mglegacy-to-cs posts one with a release.
Launchers before 1.3 read the list as upcoming events, so they hide items already published.
