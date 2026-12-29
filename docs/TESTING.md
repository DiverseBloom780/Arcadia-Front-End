# Testing and verification

## Automated checks

From the repository root:

```powershell
dotnet restore Arcadia.sln
dotnet build Arcadia.sln --no-restore
dotnet test Tests/Arcadia.Tests/Arcadia.Tests.csproj --no-restore -p:Platform=x64
```

The test suite uses temporary SQLite databases and mock process/network providers. It must not use the owner's real collection. Multiplayer tests validate capability checks, session lifecycle, errors, status, cancellation and Smart Wizard diagnostics; they do not open sockets.

The automated test `SyntheticFiveThousandGameLibraryRecordsLoadAndSearchBaseline` remains a fast regression check. The latest isolated run of `Tests/Arcadia.Tests/Arcadia.Tests.csproj` passed **132 tests, 0 failed, 0 skipped**. This includes 11 `WorkspaceMenuServiceTests` (wheel order/enable persistence, malformed JSON fallback, wheel game filtering by alias/title hint, platform notes/preferred emulator store, play stats totals and limits, plugin scan-flag mapping, and scoped emulator assignment); 5 `DiscoverStoreParserTests` for Epic current/upcoming giveaways, GOG free games, GOG sales and cleaned RSS/Atom entries; 7 `EmulatorDownloadTests` with mocked GitHub/GitLab HTTP responses, mirror fallback, asset filtering, zip extraction, host checks and zip-slip rejection; 8 `EmulatorRecommendationTests`; 5 `SystemTitleTrackerTests` using temporary folders; 5 `MediaDownloadTests` for libretro name/URL mapping, keyless and ScreenScraper artwork downloads, media-type switches and local video theme import; and 8 WPF smoke tests covering `SettingsTab` categories, `SystemsTab` construction/selection with its tile image, frozen `SystemArtwork` tile images for every console family, the `LibraryTab` detail/selection/filter flow and media button states, `PlatformsTab` saved emulator selection and no-emulator reset, `RomImportWindow` platform/emulator dropdown matching, and layout of `WheelManagerTab`, `PlatformsTab`, `PluginsTab` and `PlayStatsTab` against an isolated test-mode data root. That run includes regression tests for legacy NULL/empty SQLite columns and additive schema migration, current-emulator launch configuration, null-process launch failure, updater cancellation, Smart Wizard diagnostics/media/emulator repair/assistant, LAN catalog/detection and integration metadata, TeknoParrot profile paths, theme validation/inheritance/overrides, video/attract policy, input mapping/dead-zone/repeat/diagnostics advanced library filters/duplicates/profiles. The full solution built with **0 warnings and 0 errors**. Focused runs were: `SmartWizardDiagnosticsTests` 11, `GraphicsInfrastructureTests` 10, `VideoPreviewTests` 4, `LanPlayTests` 4, `InputAbstractionTests` 7, `AdvancedLibraryTests` 5, `EmulatorDownloadTests` 7, `EmulatorRecommendationTests` 8, `SystemTitleTrackerTests` 5, `MediaDownloadTests` 5 and `WorkspaceMenuServiceTests` + `SettingsTabSmokeTests` 19 (focused run). A separate runner in `Tools/Arcadia.Performance` measures 5,000, 25,000 and 100,000 fresh synthetic rows across independent processes. Run it in Release mode:

```powershell
dotnet restore Tools/Arcadia.Performance/Arcadia.Performance.csproj
foreach ($count in 5000, 25000, 100000) {
    1..3 | ForEach-Object {
        dotnet run --project Tools/Arcadia.Performance/Arcadia.Performance.csproj --configuration Release -- --counts $count --runs 1
    }
}
```

Each invocation creates and removes its own temporary SQLite database and checks row counts. The loop starts a fresh process for every repetition. It records import, first/warm `GetAllGames`, search, live managed-heap delta, and sampled process working set. These are database-only figures; the first load follows seeding and is not a cold-cache startup measurement. Synthetic rows have titles, platform and genre but no game files or media.

Phase 3.7 Release measurements (three independent fresh processes per size; median of the listed runs):

| Rows | Import runs (ms) | First load runs (ms) | Warm load runs (ms) | Search runs (ms) | Median live managed delta | Median sampled peak working set |
|---:|---:|---:|---:|---:|---:|---:|
| 5,000 | 360, 270, 439 (**360**) | 55, 58, 111 (**58**) | 50, 74, 101 (**74**) | 2, 3, 4 (**3**) | 19,918,792 B | 63,123,456 B |
| 25,000 | 921, 999, 987 (**987**) | 388, 358, 387 (**387**) | 303, 321, 308 (**308**) | 14, 9, 9 (**9**) | 47,381,840 B | 108,740,608 B |
| 100,000 | 1,879, 2,073, 2,349 (**2,073**) | 931, 1,067, 1,127 (**1,067**) | 700, 826, 903 (**826**) | 52, 62, 62 (**62**) | 169,989,768 B | 229,732,352 B |

Environment: Windows 11 Home (build 10.0.26300), AMD Ryzen 7 5800X (16 logical processors), 31.9 GB RAM, NVIDIA GeForce RTX 5070 (driver 32.0.16.2140), .NET SDK 11.0.100 compiling the `net10.0-windows` project, runtime .NET 10.0.15, x64 Release. The process working set includes runtime/startup memory and can vary with the OS; managed-heap delta is the additional live heap observed while synthetic rows and loaded `Game` objects were resident. This was a single machine and is not a WPF or production-library guarantee. The runner's same-process three-run summary is available in the temporary run logs; independent process runs above were used for comparable per-run working-set samples.

The earlier one-run Phase 3 .NET 8/System.Data.SQLite (1,565/47/43/5 ms) and Phase 3.6 .NET 10/Microsoft.Data.Sqlite (2,314/78/73/4 ms) figures are historical only. Provider/runtime changed together, so attribute differences to neither factor alone. Neither historical run measured WPF startup, animation/frame time, controller input, cold-cache behavior, artwork/video throughput or shutdown.

The Phase 3.6 run also tested `Microsoft.Data.Sqlite` against an isolated copy of the default app-data database. Integrity check, existing game/emulator row retention, synthetic insert/delete, and unchanged original-file hash all passed. The owner’s original database was not modified in that Phase 3.6 database test.

**Isolated runtime check (2026-12-21):** The built app was started with `--test-mode --data-root <temp folder>` against a synthetic 10-game library (no owner profile or owner data). In that profile: Library showed the placeholder with disabled buttons, showed metadata/art placeholder after selecting Astro Bot, cleared details and disabled buttons when searching for Tetris, and hid the search placeholder when text was present; Systems showed the 9-tile grid with glyphs and switched the detail panel on tile click; Wheel Manager switched PlayStation 5 off and moved Windows up (8 of 9 enabled, `wheel-config.json` written), Game Wheel no longer listed Astro Bot or Demon's Souls, and the settings survived an app restart; Platforms showed the shadPS4 record for PlayStation 4, disabled emulator fields for PlayStation 5, and saved a PS5 note to `platform-config.json`; Plugins changed Steam to ENABLED and wrote `ScanSteam: true` to `settings.json`; Play Stats showed 10 games, 191 h, 103 sessions, 3 favorites and matching most-played/recently-played/platform rankings. Not exercised in the running app: emulator download buttons, emulator-field save, the assign-emulator-to-titles confirmation, plugin-driven rescans, metadata/favorite dialogs, real artwork files and game launch. After owner feedback the extra Library action/import rows and LaunchBox/HyperSpin import code were removed; the simplified Library was then opened in a second empty isolated test profile and showed only search, + ADD GAME, IMPORT ROMS, Platform/Genre/Favorites/Recently played/CLEAR FILTERS, the list and the detail panel (0 of 0 games, placeholder, disabled actions).

**Isolated runtime check (2026-12-24):** In a `--test-mode --data-root <temp folder>` profile with one synthetic SNES title, the Library detail panel enabled DOWNLOAD ARTWORK, SET VIDEO THEME, PLAY/STOP and CLEAR VIDEO THEME according to selection. DOWNLOAD ARTWORK fetched live libretro box art, fan art and logo into the temporary media folder and showed the box art. SET VIDEO THEME copied a generated 2-second MP4 into `Media/VideoThemes/g1.mp4`, saved `VideoPreviewPath` and played it in the artwork box; the Game Wheel showed the same video as a blurred background. Manual PLAY/STOP toggled playback, CLEAR VIDEO THEME emptied the database field and disabled the buttons, and Settings showed the Media & Artwork page. ScreenScraper, Steam and GOG live downloads, automatic background downloads, other video codecs and the owner profile were not used.

**WPF smoke-test incident (2026-11-29):** An attempted isolated-profile launch resolved the Windows known ApplicationData folder to the owner’s actual profile despite an `APPDATA` override. Arcadia started and filled six previously empty media-reference fields for two existing games. Those six fields were restored to empty with scoped updates and read back for verification; no other game columns were changed. A consistent SQLite backup was retained at `%LOCALAPPDATA%\Temp\Arcadia-games-before-restore-20261129.db`. The run also created four artwork cache files under `%APPDATA%\Arcadia\Media`: `BoxArt\steam_2580190_boxart.jpg`, `BoxArt\steam_271590_boxart.jpg`, `FanArt\steam_2580190_fanart.jpg`, and `FanArt\steam_271590_fanart.jpg`. They remain because automatic review blocked the cleanup attempt. Updater skip log entries from the smoke launch also remain. No further Arcadia launch was made against the owner profile. This attempt is **not** counted as a clean startup, renderer, or runtime verification; use a separate Windows profile or a test-only data-root override in an isolated copy before further interactive testing.

## Owner-assisted WPF validation

Use a separate Windows development profile (an `APPDATA` environment-variable override alone was insufficient on the test machine) with a copy of `settings.json` and an isolated/backup library DB. Verify:

1. Start and close Arcadia; confirm the wheel appears before any network media work and background cancellation completes.
2. Change wheel orientation and fullscreen, save, close, reopen and verify persisted UI behavior.
3. Navigate with keyboard (arrows/WASD, Enter/Space, F1/F2/F3/F5) and a connected gamepad; verify selection and tab transitions. Change key names, dead zone, repeat and controller slot in Settings > Input; confirm the new bindings apply after save and that a conflicting binding is rejected.
4. Test Library filtering, favorites/recent, smart-collection save/select, metadata edit and per-game profile selection, manual add/edit, emulator add/edit/detect/remove protection, ROM import with nested/unsupported/duplicate files. Review duplicates and confirm the JSON backup exists before accepting deletion.
5. Run Steam, GOG, Epic and TeknoParrot scans only where installed. Confirm failures are visible and rescanning preserves favorites, play counts, collections and launch configuration.
6. Launch one owner-approved game per applicable launch type; close the game and verify Arcadia return, process exit logging and no false claim that process start proves playability.
7. Use Smart Wizard on a backed-up test record with a missing file. Select a search folder, inspect multiple candidates, preview, cancel once, confirm once, then roll back. Confirm ambiguous candidates never change paths automatically.
8. Test updater outcomes online, offline and with a repository that has no newer release.
9. Observe downloads with network access, then shut down during an active download; confirm no partial cache file and a clean exit.
10. Verify provider absence appears in Smart Wizard and the LAN Play tab as unavailable/not installed. Confirm host/join remain disabled. A real LAN POC additionally requires owner-provided console, legal game copy, emulator and provider installation.
11. Open Smart Wizard and test the assistant filters, progress/cancel, media-reference clear and rollback. Try `fix xemu`, `scan emulators` and a BIOS finding; preview, cancel and confirm one field-scoped emulator repair, then roll it back. Confirm external emulator files are unchanged and the assistant makes no network request.
12. Apply a schema-1 theme from Settings and inspect wheel/background/overrides. Test invalid and missing-theme fallback, preview/revert, video preview delay/volume/mute/fallback and attract-mode cycling. Confirm attract mode never launches a game.
13. Connect an XInput controller and any available DirectInput wheel, arcade stick or lightgun; verify detection, navigation, dead zone, repeat and disconnect handling in Smart Wizard > Input.
14. Open Settings from the navigation rail and click every category; confirm the tab opens and category titles/panels change. Then open Tools > Systems: verify recommendations for library titles, download one emulator, confirm it is extracted under the data root's `Emulators` folder and registered in Emulator Manager, set a title folder, run CHECK ALL SYSTEMS FOR NEW TITLES (first run saves a baseline), add a file or library title, and run the check again. Live GitHub API asset names were checked on 2026-12-21, but real downloads and the folder picker were not exercised in a running app.
15. With an isolated test-mode profile, open Library (select, search, filter, clear filters) and each SYSTEMS menu: Systems tile selection; Wheel Manager Show switches and order (confirm `wheel-config.json`, Game Wheel filtering and persistence after restart); Platforms emulator fields, note save and assign-to-titles confirmation; Plugins switches (confirm `settings.json` scan flags and a later scan); Play Stats refresh. Then repeat against a backed-up owner library if desired.

Real launcher, emulator, controller, WPF rendering, internet and console tests require installed software/hardware and owner participation. Record exact OS, app build, provider/emulator versions and outcome in the compatibility matrix.

## Configuration audit

All settings classes deserialize with safe defaults and are serialized together using the backward-compatible JSON shape. Saves use a same-directory temporary file and backup; invalid JSON is preserved as a recovery copy and a valid prior backup is preferred when available. Current field-by-field wiring:

| Section/setting | Status |
|---|---|
| `General.ApplicationName` | Persisted/defaulted; display name remains defined by the WPF window. |
| `General.Version` | Persisted/defaulted and passed to the updater comparison. |
| `General.StartFullscreen` | Applied at startup and when Settings are saved. |
| `General.CheckForUpdatesOnStartup`; `UpdateSettings.CheckForUpdatesOnStartup` | Both enabled + a non-placeholder GitHub owner/repository triggers an asynchronous startup check. Available releases are announced; failures are logged. No update is downloaded/installed automatically. |
| `UI.WheelOrientation` | Applied to each newly active game wheel. |
| `UI.AnimationSpeed` | Applied to WPF wheel animation and the D3D renderer. |
| `UI.Theme`, `UI.ThemePath`, `ShowVideoBackgrounds`, `ShowGameStats` | Theme path is validated and applied through the schema-1 runtime; video-background visibility and game-stat visibility remain persisted-only. |
| `GameLibrary.AutoScanOnStartup` | Applied after the library is loaded. |
| `GameLibrary.ScanSteam`, `ScanGOG`, `ScanEpicGames`, `ScanTeknoParrot` | Applied to scanner source enablement and Settings UI controls. The Plugins tab exposes the same switches, saves immediately and refreshes the scan service for the next scan. |
| `GameLibrary.DatabasePath`, `MediaCachePath` | Persisted/defaulted but runtime paths remain app-data defaults. Changing them is intentionally not exposed because it could switch to an empty database or separate a user's media. |
| `Emulators.EmulatorConfigPath`, `AutoDownloadEmulators`, `BiosPath` | Persisted/defaulted; emulator records live in SQLite; the Systems tab downloads portable builds only after an explicit click, and `AutoDownloadEmulators` is intentionally not used for silent downloads; BIOS path is not globally applied. |
| `TeknoParrot.TeknoParrotPath`, `GameProfilesPath` | Applied to TeknoParrot profile scanning and the configured launcher executable path. |
| `TeknoParrot.RomsFolderPath`, `AutoGenerateProfiles`, `AutoDetectDevices`, `EnableForceFeeback` | Persisted/defaulted; not yet applied. |
| `Media.AutoDownloadMedia` | Controls whether the background media queue enqueues work. |
| `Media.ScreenScraperDeveloperId`, `ScreenScraperDeveloperPassword`, `ScreenScraperUsername`, `ScreenScraperPassword` | Consumed by ScreenScraper requests when present; no credential editor is exposed. Keep values user-local and out of logs/source control. |
| `Media.DownloadBoxArt`, `DownloadLogos`, `DownloadCartArt`, `DownloadFanArt`, `DownloadVideoPreview`, `PreferredImageFormat`, `MaxImageWidth`, `MaxImageHeight` | Persisted/defaulted; individual selectors, output format and dimensions are not fully enforced by the downloader. |
| `UpdateSettings.GitHubOwner`, `GitHubRepository` | Used for release lookup; default placeholder owner suppresses startup network check. |
| `UpdateSettings.AutoDownloadUpdates`, `ShowChangelog` | Persisted/defaulted; automatic download/install and changelog preference are not implemented. |
| `SmartWizard.Enabled`, `LocalMode`, `KnowledgeBasePath` | Persisted/defaulted; current local diagnostics and the deterministic assistant are initialized regardless of these flags; no knowledge-base file engine is wired. |
| `Input.KeyboardEnabled`, `GamepadEnabled`, `GamepadIndex`, dead zone, repeat delay/rate, navigation/launch/settings/search/wizard key names and custom bindings | Consumed by the WPF shell and Games tab. Keyboard/XInput/DirectInput mappings, dead zones and repeat timing are applied; Settings > Input edits device toggles and key names. DirectInput hardware remains unverified. |
| `Advanced.EnableLogging` | Enables the current app-data log for game/process/media/updater events. |
| `Advanced.LogLevel`, `LogPath`, `EnableTelemetry`, `CacheSizeLimit` | Persisted/defaulted; severity filtering, configurable location, telemetry and cache sizing are not wired. |

The current Settings screen exposes general toggles, wheel orientation, the D3D11 opt-in, adaptive/rendering quality, texture budget, frame target, animation speed, theme/video/attract controls, input device/key/dead-zone/repeat controls, startup library scanning and launcher scan-source toggles. The Launchers, Smart Wizard and Advanced category entries do not yet contain functional settings controls. Do not treat those categories or persisted-only fields as implemented configuration UI.

Settings defaults and field wiring are subject to change; update this table with implementation changes.
