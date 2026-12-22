# Achievement Overlay

[![Build](https://github.com/AnotherSava/achievement-overlay/actions/workflows/build.yml/badge.svg)](https://github.com/AnotherSava/achievement-overlay/actions/workflows/build.yml)

*Steam-style achievement popups for games running in the Goldberg Steam Emulator.*

A Windows background app that sits in the system tray. The emulator records every unlock in a JSON file; Achievement Overlay watches those files and slides a Steam-style popup over the game the moment one changes. It does not hook or inject into the game. The optional gamepad panel can pause the foreground process while the panel is open, and resumes it when the panel closes.

![Achievement notification](docs/screenshots/sample-notification.png)

## Features

- **Steam-style notifications** — achievement icon, name and description slide in at the corner of the display you choose
- **Adjustable popup** — set its position, width, background colour, opacity and font, with a **Show me** preview. Text colours are worked out from the background you pick, so a light popup flips to dark text rather than becoming unreadable
- **Recent achievements** — press Ctrl+Shift+H to review the last few unlocks, and to check the overlay is alive
- **Current game** — press Ctrl+Shift+J for the full achievement list of the game that is running: icon, name, description, obtained or not, unlock date, and progress (current/max) where the file has it
- **All games** — press Ctrl+Shift+G, or use the tray menu, for every tracked game with an obtained count and the same per-achievement detail. Filter by game name, or show only obtained or not obtained achievements. Each row has the achievement's icon (the gray one while it is locked) and a button that searches YouTube for the English achievement name. Each game has one «Руководства Steam» button
- **Kept after the game is gone** — the first time a game's `steam_settings` is read, its names, descriptions and both icons are copied to `cache/<appid>/` next to the app. Lists and popups use that copy when the game folder is no longer there
- **Screenshot on unlock** — a full unlock saves a PNG of the monitor the popup is on under `Screenshots/<appid>/`. With no game window, that is the primary monitor. Progress updates are not captured, and achievements already unlocked at startup are not either. Turn it off under Settings → Notifications, «Скриншот при получении ачивки»; an empty folder means `Screenshots` next to the app
- **Send unlocks** — optionally POST each new unlock to a server you name. The popup does not wait on the request; a failure is retried and kept until the server accepts it, and the same achievement is not sent twice
- **Add game wizard** — generates a game's achievement metadata from the Steam Web API, filling in hidden descriptions from SteamDB
- **Automatic game detection** — scans the folders you name for games carrying achievement metadata; the tray's **Обновить список игр** rescans them while the app keeps running
- **Other emulators** — a game whose unlock file carries its own achievement names is tracked with no configuration at all
- **Setup confirmation** — a one-time "Gearhead" popup confirms tracking works before the first real unlock
- **Multi-monitor support** — notifications appear on the monitor holding the foreground window, with correct DPI scaling across mixed-DPI setups
- **Unlock sound** — the built-in sound, or a `.wav` of your own
- **Per-game settings** — a game that arrived with its own `steam_settings/` can supply its unlock sound, display duration and font, for that game only
- **Settings window** — every option has a field, and saving applies it straight away without a restart
- **Report a problem** — collects one game's settings, log and achievement files into a single file you read before attaching it to an issue, with your other games and any API keys left out
- **Gamepad panel** — hold View+Menu (or press Ctrl+Shift+O) for a PS5-style panel over the game: achievements, stratege tips, screenshots. A keyboard does the same as the controller. Borderless windowed is required; exclusive fullscreen cannot show it
- **Power menu** — the library's top-right **Выключение компьютера** button opens a power dialog. X on the gamepad (or the X key) opens it from the library too: X shuts the computer down, Y puts it to sleep, B (Esc) closes the dialog and leaves you in the library
- **Start with Windows** option

## Hotkeys

| Action | Default | Where to change it |
| --- | --- | --- |
| Recent achievements | Ctrl+Shift+H | Settings → General |
| Current game achievements | Ctrl+Shift+J | Settings → General |
| All games | Ctrl+Shift+G | Settings → General |
| Gamepad panel | Ctrl+Shift+O, or hold View+Menu for 500 ms | Settings → General, «Панель и геймпад» |

Click the shortcut field and press a combination; Backspace clears it. The tray menu still opens each list. Esc closes a list that is open. The current-game list also closes with Esc while a game has focus.

## Gamepad panel

Settings → General, «Панель и геймпад». It is on by default.

The controller is read as a standard Xbox pad (XInput). A Flydigi Vader 4 Pro does that in XInput mode. In Flydigi Space Station, map an M-button to View+Menu (Back+Start) if you want one paddle to open the panel. The Guide button is not used. Other openings are LB+RB+View, View held, Menu held, or LB+RB. The same panel opens and closes with Ctrl+Shift+O.

D-pad, the left stick, or the arrow keys move the highlight. With no tracked game running, the panel is a row of rectangular 460:215 game tiles ordered like All games, by the latest unlock. The selected game fills the background with its Steam artwork when «Использовать изображение игры для фона» is on, and shows its title, progress, and full Steam description. The **Играть**, **Ачивки** and **Полезное** buttons sit at the bottom left, and **Выключение компьютера** is at the top right. Left and right change the game, down moves to the buttons, and up returns to the tiles. A or Enter on a tile opens the game's Overview; A or Enter on a button opens that section, or launches the game for **Играть**. A tap of Menu launches the selected game straight away. B returns from the buttons to the tiles, and B on the tiles closes the panel. LB/RB or Q/E switch between **Игры** and **Архив**. Those tabs are bare text like the PS5 top row and carry no counts; the subtitle under **Библиотека** reads how many games are installed on the PC or in the archive. With a tracked game running, the panel opens on that game.

In a game the list is the left third and the selected achievement fills the rest: its icon, text, the unlock screenshot when one was saved, and stratege tips, or «Собрать подсказки» when none are cached. Right, A, or Enter moves into the tips; there, up and down scroll, the triggers or Page Up / Page Down move a page, Y or Tab cycles links and pictures, and A or Enter opens the focused link in the browser and closes the panel. A picture or the screenshot opens full screen inside the panel; B closes that. Left or B returns to the list. B or Esc on the list closes the panel, or returns to the games when the panel was opened from them. L1/R1 or Q/E change the filter only while the list has focus: Неполученные (the one the panel opens on), then Полученные, then Все. The bottom of the panel shows the hints for the pane that has focus. A focused link or picture shows its own hint. The white outline is that focus.

When a tracked game is the foreground window, the panel sits over that monitor and shows that game. A tracked game still running behind another window is found by its process path too, so the panel opens on it instead of the library; only when no tracked game is running does it open the library. «Ставить игру на паузу при открытии панели» suspends the foreground process and resumes it when the panel closes, including after a crash on the next start. Explorer, this app, and the exe names in «Не ставить на паузу» are left running.

Exclusive fullscreen cannot show a window over the game. Use borderless windowed.

The current-game list prefers the game in front. If that window is not a tracked game, it uses a tracked game that is running, then the game that last updated an achievement this session, then the unlock file written most recently.

Both list windows are in Russian. A game is titled with the name Steam publishes for its appid (cached in `game-names.json` after the first lookup, so a later open works offline); if the store cannot be reached, the folder name is used. Games are ordered by the newest unlock, and games with nothing earned yet sit at the end.

Each achievement has a play button. It searches YouTube for `{game name} {english achievement name} achievement` — the English name, even when the row itself is in another language. «Руководства Steam» is one button per game, in the header, and opens `steamcommunity.com/app/{appid}/guides/` with no search.

The cache lives next to the executable: `cache/<appid>/achievements.json` (including the English name) and `cache/<appid>/icons/`. Screenshots are `Screenshots/<appid>/<yyyy-MM-dd_HH-mm-ss>_<achievement name>.png`, in the folder from Settings or in `Screenshots` next to the executable when that folder is left empty.

Opening either achievement list loads how-to-get tips from stratege.ru, one request at a time. They are cached in `tips/<appid>.json` for 14 days (a miss for 7). «Обновить подсказки» fetches them again. The switch is Settings → Notifications, «Загружать подсказки с stratege.ru». A file that already existed when the app started is a silent baseline; the first unlock written after that is shown, including when the game's save folder appears only after startup.

## Sending unlocks

Settings → Sync. Off until you turn **Send unlocks** on. Only unlocks that happen while it is on are sent.

| Setting | Default | Meaning |
| --- | --- | --- |
| Send unlocks | Off | Post each new unlock. The popup never waits for the server |
| Endpoint | `http://IPHOST/api/update_achievement` | Where the request goes. Replace `IPHOST` with your server |
| User ID | 0 | Integer sent as `user_id` |
| Time offset (hours) | 3 | Added to the time in the unlock file. 0 sends that time unchanged |

The request body is JSON: `appid` (integer), `achievement_name` (the achievement's API name), `obtained_time` (the file's unlock time plus the offset, in unix seconds), `user_id` (integer). Success is HTTP 200. Anything else, including the network being down, is retried a few times and then kept and sent later — including after a restart. An achievement the server has already accepted is not sent again.

## Build

Windows, with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (the `10.x` line; a 10.0 SDK such as 10.0.405 is enough). The app is WPF and WinForms, so it does not build on macOS or Linux. From the repository root:

```
dotnet restore
dotnet build src/AchievementOverlay.csproj -c Release
dotnet test tests/AchievementOverlay.Tests.csproj -c Release
```

The build writes `src/bin/Release/net10.0-windows/AchievementOverlay.exe`, with `config.json` beside it. Run that exe.

To publish the same way the release workflow does, two packages:

```
dotnet publish src/ -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/self-contained
dotnet publish src/ -c Release -r win-x64 --self-contained false -o publish/framework-dependent
```

The self-contained result is one file, `publish/self-contained/AchievementOverlay.exe`, plus `config.json` next to it. It needs no installed runtime. The framework-dependent result is `publish/framework-dependent/` and needs the .NET 10 Windows Desktop runtime on the machine that runs it.

GitHub Actions runs that build and the tests on every push and pull request. It uploads a zip only for a `v*` tag (artifact `release-zips`: a self-contained zip and a framework-dependent zip). A pull request run does not attach a downloadable build.

## License

[GPL-3.0](LICENSE)

---

See full project documentation at **[anothersava.github.io/achievement-overlay](https://anothersava.github.io/achievement-overlay/)**:

- [Installation](https://anothersava.github.io/achievement-overlay/pages/installation)
- [Usage](https://anothersava.github.io/achievement-overlay/pages/usage)
  - [Tray menu](https://anothersava.github.io/achievement-overlay/pages/usage/tray-menu)
  - [Settings](https://anothersava.github.io/achievement-overlay/pages/usage/settings)
  - [Configuration](https://anothersava.github.io/achievement-overlay/pages/usage/configuration)
  - [Adding a game](https://anothersava.github.io/achievement-overlay/pages/usage/adding-a-game)
  - [Per-game settings](https://anothersava.github.io/achievement-overlay/pages/usage/per-game-settings)
  - [Other emulators](https://anothersava.github.io/achievement-overlay/pages/usage/other-emulators)
  - [Playnite](https://anothersava.github.io/achievement-overlay/pages/usage/playnite)
- [Troubleshooting](https://anothersava.github.io/achievement-overlay/pages/troubleshooting)
- [Development](https://anothersava.github.io/achievement-overlay/pages/development)
  - [GBE reference](https://anothersava.github.io/achievement-overlay/pages/development/gbe-reference)
  - [Replaying a report](https://anothersava.github.io/achievement-overlay/pages/development/replaying-a-report)
- [Privacy](https://anothersava.github.io/achievement-overlay/pages/privacy)
