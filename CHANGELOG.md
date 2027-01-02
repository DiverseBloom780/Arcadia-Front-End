# Changelog

All notable changes to Arcadia will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

> Historical release entries below were inherited from earlier project documentation. They are not runtime verification; use `docs/FEATURE_INVENTORY.md` and `docs/COMPATIBILITY_MATRIX.md` for evidence-based current status.

## [Unreleased]

### Free artwork sources for PlayStation and non-Steam PC titles (2027-01-02)

- Fixed DOWNLOAD ARTWORK failures for titles that had no free artwork source. PlayStation 4 and PlayStation 5 games now download box art, fan art and preview videos from the public PlayStation Store (by title ID or strict name search) without an account. Non-Steam PC and other titles now get box art, fan art and logos from the Steam store with the same strict name matching, plus the existing Steam microtrailer video theme. PlayStation images and videos are accepted only from Sony media hosts.
- ScreenScraper failures now show the service response (for example HTTP 403) and explain that developer credentials are needed; a normal ScreenScraper member login alone does not enable the API. The missing-artwork message lists the free sources that were tried instead of saying that no artwork source exists. The Settings > Media & Artwork caption explains the free sources and optional developer credentials.
- Added 5 mocked-HTTP tests (PS4 PlayStation Store by title ID, PS5 PlayStation Store name search, Steam store images and logo for a non-Steam title, ScreenScraper HTTP 403 message, and the no-match message with tried sources), so the suite is now **157 passing tests**, 0 failed; the build has 0 warnings and 0 errors. Live checks on 2027-01-02 in a temporary test-mode root downloaded PlayStation Store box/fan art and a preview MP4 for Bloodborne (PS4), PlayStation Store box art for ASTRO BOT (PS5), Steam store art, logo and trailer for Portal 2 and God of War Ragnarök, and libretro art for Super Mario World. The Library button in the running app was not clicked through.

### Credential fields stay in Settings while typing (2026-12-31)

- Global keyboard navigation now pauses while a text box, password box or editable combo box has focus. Before, typing `a` in a ScreenScraper credential field used the default "previous tab" hotkey and moved from Settings to LAN Play, discarding unsaved values. `Escape` in a focused field also no longer opens the exit prompt.
- Build has 0 warnings and 0 errors; the existing 152 tests pass. The typed-input fix was not tried in a running app.

### Free Steam trailer video themes (2026-12-31)

- Video themes now download without an account from Steam store microtrailers when ScreenScraper is not set or finds no video. Steam library games use the saved Steam App ID; other titles search the public Steam Store by game name with strict matching (exact name or a known edition suffix), then download the short MP4 microtrailer from Steam's CDN and save it as the title's video theme.
- ScreenScraper stays optional for its own theme videos and images. The Library missing-video message and the Settings > Media & Artwork caption now explain the free Steam trailer source. Steam store endpoints are undocumented and can rate limit requests.
- Added 2 mocked-HTTP tests for the Steam name-search trailer download and the saved Steam App ID path, so the suite is now **152 passing tests**, 0 failed; the build has 0 warnings and 0 errors. Live checks on 2026-12-31 confirmed the public Steam store search and trailer list responses and that a returned microtrailer URL serves `video/mp4`; the app download flow itself was not run.

### PlayStation artwork lookup by title ID and name (2026-12-31)

- Artwork downloads now find the PlayStation title ID (`TITLE_ID` from `PARAM.SFO`, or patterns such as `CUSA-00900`, `PPSA-01234` or `SLUS-20946` in folder, file or title text) and use the game name instead of `eboot`.
- ScreenScraper requests now include `systemeid` for PlayStation platforms (PlayStation 1-5, PSP, Vita), `serialnum` with the normalized title ID when present, and `romnom` with the resolved game name. If the title-ID request fails, the service retries by name with the same system ID. PlayStation 4 is now mapped to libretro thumbnails (keyless, limited box art), and libretro lookups ignore the generic `eboot` file stem.
- Added 3 tests (title ID parsing from PARAM.SFO and folder/title fallbacks, ScreenScraper PlayStation 4 title-ID and name request, and name retry after a failed serial lookup) plus libretro PlayStation 4 candidate checks, so the suite is now **150 passing tests**, 0 failed; the build has 0 warnings and 0 errors. ScreenScraper requests were tested with mocked HTTP only; live ScreenScraper requests and PlayStation 4/5 artwork files were not downloaded.

### PlayStation eboot titles and library removal (2026-12-31)

- PlayStation game folders with an `eboot.bin` executable now show the game name instead of `eboot`. `GameTitleResolver` reads the `TITLE` field from `PARAM.SFO` (`sce_sys\param.sfo`, next to `eboot.bin` or one folder above) and falls back to the game folder name. ROM import, manual **+ ADD GAME** and the Systems folder title check use it. Manual add now treats `eboot.bin` as a PlayStation game and needs a saved PlayStation emulator.
- Existing library entries titled `eboot` or `eboot.bin` are repaired on startup only when their path is a PlayStation eboot file and the resolved name is different. User-chosen titles are not changed. The repair updates only the `Title` column and logs a warning if it fails.
- Added **REMOVE FROM LIBRARY** to the Library detail panel. It asks for confirmation, deletes only the library row and its playlist links, keeps the game files and media on disk, clears the selection and refreshes the list and filters.
- Added 4 tests (PARAM.SFO and folder title resolution, eboot ROM import and title repair, single-game deletion with playlist cleanup, Systems eboot folder titles) and extended the Library WPF smoke test for the remove button and removal flow, so the suite is now **147 passing tests**, 0 failed; the build has 0 warnings and 0 errors. The new button and dialog were not viewed in a running app.

### Installer, automatic GitHub releases and in-app updates (2026-12-29)

- Added a per-user Windows installer (`ArcadiaSetup-<version>.exe`) built by `build-installer.ps1`. The setup embeds the published single-file `Arcadia.exe` (about 75 MB; setup about 118 MB), installs to `%LocalAppData%\Programs\Arcadia` without administrator rights, creates a Start Menu shortcut and an optional desktop shortcut, writes an Apps & features entry under HKCU, backs up the previous executable to `backup\Arcadia.previous.exe` and writes `install.json`. It supports `--silent`, `--dir`, `--wait-for <pid>`, `--relaunch` and `--no-*` test switches. `Arcadia.exe --uninstall` removes the program files, shortcuts and uninstall entry and keeps `%AppData%\Arcadia` user data.
- Added `.github/workflows/release.yml`: every push to `main` runs the tests, builds the installer and publishes GitHub release `v<version>` with the setup executable and `.sha256` checksum. The first release uses the shared `Directory.Build.props` version 1.1.0; later pushes increment the patch version. See `docs/RELEASE_AND_UPDATES.md`.
- Reworked the updater for real installation. `GitHubUpdater` reads release assets and picks `ArcadiaSetup*.exe` plus its `.sha256`; `UpdateInstallerService` downloads to `%TEMP%\ArcadiaUpdate`, verifies the SHA-256 checksum and starts setup with `--silent --wait-for <pid> --relaunch`. The Updater tab has **DOWNLOAD & INSTALL UPDATE** with progress; the startup check can start the same install after a **Yes** click. The current version now comes from the build (`AppVersion`), and old placeholder GitHub owner/repository settings migrate to `DiverseBloom780/Arcadia-Front-End`.
- Added **GitHub access token** to Settings > General (password box, or the `ARCADIA_GITHUB_TOKEN` environment variable) because the GitHub repository is private; anonymous update checks cannot see its releases.
- Added 11 tests for release asset selection, API asset URL preference for private repositories, trusted download hosts, mocked download with the octet-stream header and checksum verification/mismatch rejection, setup option parsing, payload extraction safety, backup/update install, uninstall integration and settings/default migration, so the suite is now **143 passing tests**, 0 failed.
- Fixed private-repository asset downloads after a live check of release v1.1.0: with the owner token, the release page URLs (`github.com/.../releases/download/...`) returned HTTP 404, while GitHub API asset URLs (`api.github.com/.../releases/assets/<id>` with `Accept: application/octet-stream`) redirect to a signed download and work. `GitHubUpdater` now records each asset's API URL and uses it when trusted (otherwise the release page URL), and `UpdateInstallerService` requests API assets with the octet-stream media type. The fixed updater downloaded the published `ArcadiaSetup-1.1.0.exe` (124,225,194 bytes) with SHA-256 `aa91d104f5f74b2f443aea502025676302fa5e72a92cc7d5f9aa338a1387d835`, matching the release checksum. The next push publishes this fix as the next automatic patch release.
- Runtime checks on 2026-12-29: built installer 1.1.0 (118.3 MB), silent install and overwrite install with backup, installed single-file app started in an isolated `--test-mode` profile, install with registry entry and shortcuts, full uninstall removing the registry key, shortcuts and program folder, and the setup window layout. Push `a4675e9` ran workflow `Build and release installer` (run 52459550171) successfully and published GitHub release `v1.1.0` with `ArcadiaSetup-1.1.0.exe` (124,225,194 bytes) and its `.sha256`. A token-authenticated live updater check detected `v1.1.0` from 1.0.0, reported `UpToDate` at 1.1.0, and downloaded and checksum-verified the release setup; the anonymous check returned the private-repository message. Starting setup from inside the running app and updating the owner profile were not exercised; see `docs/TESTING.md`.

### Per-title video themes and artwork downloader (2026-12-24)

- Added a media section to the Library detail panel. **SET VIDEO THEME** copies a local video (MP4, M4V, WMV, AVI, MKV, WEBM or MOV) to `Media/VideoThemes`, saves it on that title and starts a looping preview inside the artwork box; **PLAY VIDEO THEME / STOP VIDEO** controls playback, and **CLEAR VIDEO THEME** removes the reference from the title without deleting the file. The Game Wheel uses the same per-title video theme as its animated background.
- Added **DOWNLOAD ARTWORK** for the selected title. It fills missing box art, fan art, logo and video theme without overwriting existing files. Sources are Steam's public image CDN for Steam titles, GOG's public product API for GOG titles, libretro-thumbnails on `raw.githubusercontent.com` for common console systems (no API key or account), and ScreenScraper when developer credentials are set (adds video theme downloads).
- Added a **Media & Artwork** page in Settings for automatic media download, media-type switches and optional ScreenScraper developer/user credentials. The artwork cache now rejects text responses except for safe libretro symlink targets.
- Added 5 service tests for libretro name/URL mapping, missing-media download and skip behavior, media-type switches, ScreenScraper video/artwork mapping with mocked HTTP, and local video theme import/backup validation, plus one WPF smoke test for the Library media buttons, so the suite is now **132 passing tests**, 0 failed.

### Import ROMs dropdown fix (2026-12-24)

- Fixed the Import ROMs window so **Platform / system** is a dropdown instead of a free-text box. The list covers systems from the library, saved and detected emulators, `EmulatorCatalog` and the download catalog, grouped by canonical system name.
- The **Emulator** dropdown now lists saved emulators and emulators detected on the PC (marked `(installed)`), and choosing an emulator fills its extensions and switches the platform to a matching supported system. A detected emulator is saved to Emulator Manager when you import with it. **MANAGE EMULATORS** opens Emulator Manager with the selected system filled in when no emulator exists yet, then refreshes both lists.
- Added one WPF smoke test for the Import ROMs window dropdowns and automatic platform/extension match, so the suite is now **126 passing tests**, 0 failed.

### Systems tile artwork (2026-12-24)

- Rebuilt the Systems tile banners as original, code-drawn vector scenes in the style and colors of each system. Each scene draws a simple console silhouette from shapes: PlayStation 5, 4, 3, 2, 1, Portable and Vita; Xbox Series X and S, Xbox One, Xbox 360 and Original Xbox; Nintendo Switch, Wii U, Wii, GameCube, SNES, NES, Nintendo 64, Game Boy, Game Boy Advance, Game Boy Color, Nintendo DS and Nintendo 3DS; Sega Genesis, Dreamcast and Saturn; Atari 2600, Arcade, Windows and a generic fallback for other names. No external images or logos are used.
- Added canonical system aliases for Xbox One, Xbox Series X, Xbox Series S, PlayStation Vita, Wii U, Nintendo 3DS, Sega Genesis, Dreamcast and Sega Saturn, plus matching tile glyphs. Added two tests (system alias mapping and frozen tile images for every artwork family), so the suite is now **125 passing tests**, 0 failed.

### Platforms emulator list fix (2026-12-24)

- Fixed the Platforms **ASSIGNED EMULATOR** dropdown so it is usable for adding an emulator to a system. It now lists saved emulators plus emulators detected in common install folders (marked `(installed)`), and a detected emulator is saved to Emulator Manager when you keep it. Added an **ADD EMULATOR** button that opens Emulator Manager with the selected system already filled in; after saving, the new emulator is selected for that platform. Added one WPF smoke test for the Platforms emulator selection, so the suite is now **123 passing tests**, 0 failed.

### Workspace menus and Library detail fix (2026-12-21)

- Fixed the Library detail pane: selecting a game now shows its artwork or an art placeholder, metadata, launch mode and play time, enables the favorite, edit and launch buttons, and scrolls when content is long. Searching or filtering now clears the details and disables the buttons when the selected game is no longer listed; if the selected game stays visible, the selection is kept. The search placeholder now hides whenever the box contains text.
- Simplified the Library screen after owner feedback. Removed the extra action buttons (EMULATORS, DUPLICATES), smart-collection save controls, and the "Switch from" LaunchBox/HyperSpin import row. The screen now has search, + ADD GAME, IMPORT ROMS, Platform/Genre/Favorites/Recently played filters, CLEAR FILTERS, the game list and the detail panel. Removed the unrequested LaunchBox/HyperSpin importer service, its tests, the library migration catalog and the two importer entries from Plugins; the empty-library message no longer mentions them.
- Rebuilt **Systems** as a card grid with original, code-drawn gradient banners and system glyphs. Selecting a tile shows the recommended emulator with its reason, download options and title folder in a detail panel.
- Added **Wheel Manager**: lists systems with title counts, up/down ordering and Show switches. Changes save automatically to `wheel-config.json`. Disabled systems are hidden from the Game Wheel, and the saved order also sets the Systems tile order.
- Added **Platforms**: platform list, assigned emulator, an editor for that emulator's executable path, working directory, command line template and extensions, launch variable reference, firmware/BIOS notes, platform notes saved in `platform-config.json`, and a confirmed action that assigns the chosen emulator to the platform's library titles without moving files or changing launch type.
- Added **Plugins**: built-in connectors, importers and tools only; there is no remote store or plugin download. Steam, Epic Games, GOG and TeknoParrot switches map to the existing library scan settings and save immediately.
- Added **Play Stats**: read-only totals, hours, sessions, favorites, completion, most played, recently played and per-platform bars from the local library.
- Added 13 automated tests (11 service tests for wheel management/filtering, platform config, play stats, plugin scan flags and emulator assignment; 2 WPF smoke tests for the Library detail flow and the new menu tabs). Six LaunchBox/HyperSpin importer tests were removed with that feature, so the suite is now **122 passing tests**, 0 failed; the build has 0 warnings and 0 errors. Runtime checks on 2026-12-21 used the built app with `--test-mode --data-root <temp>` and a synthetic 10-game library; the simplified Library was also opened in a second empty isolated profile. See `docs/TESTING.md`. Owner data, real downloads and game launches were not used.

### Settings crash fix and Systems hub (emulator downloads, recommendations, new-title checks)

- Fixed the Settings crash: `SettingsCategories_SelectionChanged` fired while `InitializeComponent` was still loading the XAML and dereferenced `CategoryTitle` before that named field existed. The handler now guards the field. Added a WPF layout smoke test that constructs `SettingsTab`, lays it out and selects every category; it failed with the same `NullReferenceException` before the fix and passes after it.
- Added the **Systems** screen (navigation rail > Tools > Systems). It lists each system from the library and download catalog, shows a library-based emulator recommendation with its reason, offers one-click portable downloads and keeps a title folder per system.
- Added `EmulatorDownloadCatalog` and `EmulatorReleaseService` in `Arcadia.Emulators`. Catalog entries: SharpEmu and KytyPS5 (PlayStation 5; SharpEmu lists experimental PS4 backward-compatibility work), shadPS4 (PlayStation 4), PPSSPP (PlayStation Portable), xemu (Original Xbox) and melonDS (Nintendo DS). The service reads public GitHub releases or GitLab releases, prefers stable Windows x64 `.zip` assets, falls back through configured sources (SharpEmu has a GitLab mirror source) and validates download hosts (https GitHub/GitLab only).
- Downloads only start when the user clicks a button. The service streams to a staging folder with progress, checks the release asset size, rejects unsafe archive paths (zip-slip), extracts, flattens a single root folder and registers the emulator in Emulator Manager. It never runs installers, never elevates and never installs silently; firmware and game dumps remain user-supplied.
- Added `EmulatorRecommendationService`: groups library titles by normalized system name (aliases plus title-keyword hints only when the platform is missing), ranks catalog emulators from title counts and related-platform hints, marks installed emulators and explains each pick from real library data. It makes no per-game compatibility claims.
- Added `SystemTitleTracker`: saves title folders and per-system snapshots in `system-tracking.json` under the Arcadia data root. The first check saves a baseline; later checks report newly added library titles and new files in the system folder. Changing a folder resets that folder's baseline. Missing folders are reported without stopping other systems.
- Extended `EmulatorCatalog` with SharpEmu and KytyPS5 detection metadata. Added 21 automated tests (download lookup/fallback/extraction/security, recommendation ranking, title tracking and the two WPF tab smoke tests); the total is now **122 passing tests** with a clean build (0 warnings, 0 errors). Live release asset names were checked through the GitHub API on 2026-12-21; the Systems tab was not clicked through in a running app.

### Discover tab and store giveaway fixes

- Rebuilt Epic parsing: lists current free games (`FREE NOW · ends …`) and upcoming free games (`FREE SOON · …`), reads prices when present, ignores non-giveaway items and builds valid store links. "Mystery Game" placeholders and broken slugs now open the Epic free-games page instead of a broken link.
- Added a dedicated GOG FREE GAMES tab backed by the GOG catalog free-price filter (`price=between:0,0`), excludes demos/playtests and labels 100%-off items as `FREE TO KEEP`. The GOG ON SALE tab now uses tolerant parsing with discounts, final and base prices.
- Added `DiscoverStoreParser` with 5 automated tests for Epic current/upcoming/mystery items, GOG free filtering, GOG sales and error tolerance.
- Hardened Discover feeds: browser user agent and compressed responses, per-source error tracking shown in the status line and failed tabs, HTML tag/entity cleaning for RSS descriptions, local date formatting, Atom `alternate` link preference and de-duplicated emulation entries.

### Aurora redesign

- Replaced the visual system with the Aurora design language: new palette/brushes, implicit control styles and component library (cards, buttons, navigation rail, caption buttons, badges, key caps) while keeping legacy resource keys.
- Rebuilt the main shell: custom title bar with drag/maximize/minimize/close, free-forever badge, search pill, clock, quick scan, grouped navigation rail with active highlight, footer key hints and a no-paywalls card. Fullscreen now toggles only the window state so the custom chrome is always shown.
- Restyled Game Wheel, Library, Discover, Smart Wizard, LAN Play, Settings, Updater, Emulator Manager, ROM Import and wheel host views. All control names, handlers and behaviors were kept.
- Added `docs/REDESIGN.md`. Visual behavior is compiled but not yet viewed at runtime.

### P1.8–P4.18 implementation (source and automated tests)

- Added field-scoped emulator configuration discovery, preview, validation, backup, history and rollback. xemu uses the documented `-dvd_path "{rom}"` template; PCSX2 and PPSSPP retain positional `{rom}`. External emulator files are never edited.
- Added a version-1 theme runtime with optional wheel, artwork, color, opacity, transition, layer, platform/game override and JSON `BasedOn` inheritance fields. Inheritance has cycle detection and a safe default fallback. Existing schema-2 rejection is retained.
- Added selected-game video previews, idle detection and attract-mode wheel cycling with delay, cancellation, volume/mute, image fallback and cleanup. Attract mode never launches a game.
- Added read-only LAN integration-mode and operation metadata for emulator-native netplay, System Link, native LAN, local wireless, tunneling and external relay. Programmatic host/join remains disabled.
- Added a logical input layer with keyboard, XInput and DirectInput mappings, configurable dead zones, repeat delay/rate, controller slots, connection events and Smart Wizard input diagnostics. DirectInput is read-only and does not alter emulator controller files.
- Added additive `Games.EmulatorProfileId`, `Playlists` and `PlaylistGames` schema, per-game emulator profiles, favorites/recent views, advanced filters, dynamic smart collections, metadata editing and explicit duplicate review with a JSON recovery backup.
- Latest isolated verification: **83 automated tests pass**, with a clean solution build and zero warnings/errors. No Arcadia launch, owner-data write, emulator launch, network change or hardware test was performed. Theme, video, WPF input, DirectInput and UI behavior remain runtime-unverified until the owner runs the application.

### Frontend corrections

- Fixed search-result launch so the selected game, not the first wheel item, is launched after the wheel loads.
- Filled the updater version and result text; fixed protected-emulator removal handling, RSS/Atom Discover parsing, missing developer/publisher text, stale fan art, ROM-import extension updates, main-window key handling and search focus.
- Added honest placeholders for settings categories without controls; PS4 manual add now requires a configured PS4/Layra emulator.
- Made legacy NULL/empty SQLite values load safely and split Smart Wizard cover-art and description findings; Smart Wizard now uses the active media service.
- Removed a stale duplicate settings model and an unused startup file; media shutdown starts before the window closes.

### P0 data safety and launch correctness

- Added an additive, transactional SQLite migration for missing `Games` columns and a legacy-schema test; existing rows and indexes are retained.
- Removed production `ApplicationDataPaths` fallbacks from media services and the parameterless main-window path; stopped copying the unused settings template.
- `GameLauncher` now resolves the current emulator executable/template/working directory by `EmulatorId`, and file launches fail when no process starts. URI launches still allow a null process.
- Disposed wheel/D3D resources on tab switch and close, removed the legacy `GameWheel` rendering leak, and closed async lifetime gaps for library loads, media updates, gamepad polling and texture decodes.
- Added updater cancellation/timeout and a cancel action; no automatic install was added.

### P1 Smart Wizard

- Added emulator configuration, TeknoParrot profile/GamePath, hardware, missing-media-file and duplicate-game diagnostics.
- Added reversible media-reference clearing with preview, history and rollback. Path repair remains conflict-checked.
- Added a deterministic local assistant for filtering findings and explaining launch checks; it makes no network or AI calls.

### P2 LAN Play

- Added a read-only LAN provider catalog and configured-emulator detection, expanded xemu required-file readiness, and added a LAN Play tab with provider status and compatibility checks. Host/join remain disabled because no real adapter exists.

### P3/P4 graphics and emulator work

- Added D3D11 unload cleanup, applied animation speed to the D3D renderer, and moved the renderer status into a popup so WindowsFormsHost airspace does not hide it.
- Expanded configured-emulator detection for xemu, PPSSPP, Ryujinx, Xenia, melonDS, MAME and shadPS4.
- TeknoParrot integration now uses configured installation/profile paths, reads `GamePath`, and the launcher rejects a missing current profile path before starting TeknoParrot.

### Phase 3.7 — Performance and reliability

- Added an isolated Release benchmark runner for fresh 5,000, 25,000 and 100,000-game SQLite databases; recorded repeated database-only timings and memory observations in `docs/TESTING.md`.
- Reworked scan/import duplicate checks to load stable identities once per transaction and reuse a parameterized insert command. Legacy databases retain the same schema and four existing indexes; no migration was added.
- Registered an xemu readiness provider with the Smart Wizard. It detects an already configured xemu executable/version and reports conservative per-game System Link requirements; it does not launch an emulator or configure networking.
- Added provider tests for configured/missing xemu and unsupported-platform results. Latest isolated verification: 32 automated tests pass; the full solution and benchmark runner compile with zero warnings/errors.
- Changed Smart Wizard result rows to a recycling virtualized WPF list while retaining existing result cards and repair actions; diagnostic computation and result storage remain fully materialized.
- Updated the Smart Wizard and LAN Play status docs with scale limitations, per-emulator networking distinctions and upstream evidence. No LAN transport or third-party adapter is implemented.

### Phase 3.6 — Security Remediation and Platform Modernization

- Retargeted the full solution and tests to .NET 10 LTS while retaining WPF, SharpDX and existing project boundaries.
- Replaced System.Data.SQLite 1.0.119 with Microsoft.Data.Sqlite 10.0.15; retained the SQLite file format and added bounded timeout behavior.
- Removed the legacy SQLite/EF6 and .NET 8 compatibility dependency closures that caused the reported vulnerability advisories; fresh .NET 10 NuGet audit is clean.
- Sanitized machine-specific paths from the tracked settings template and ignored the root local settings file and PKCS#12 signing containers.
- Added security, release, dependency, SQLite compatibility, benchmark and tracked-artifact reports. No source publication, signing, obfuscation, tracked-artifact cleanup or license change was performed.

### Phase 3 — Integration, Validation and Expansion (in progress)

- Added a dependency-free multiplayer provider/session contract with capability, compatibility, availability, connection, lobby visibility and structured error models.
- Added a coordinator for provider registration, compatibility checks, session lifecycle, cancellation and explicit provider faults.
- Connected multiplayer provider readiness to Smart Wizard diagnostics; no real provider adapter or network transport is registered.
- Added mock-provider tests and a temporary 5,000-record library loading/search baseline.
- Added permanent project instructions, feature/compatibility/testing inventories, Smart Wizard and LAN Play architecture notes, vision and roadmap documentation.
- Audited remote/worktree divergence and local license/configuration risks without pushing or changing license terms.
- Added an owner-review IP and dependency licensing audit; no licensing, source publication, or dependency changes were made.

### Phase 2 — Reliability, Configuration and Smart Wizard

- Added atomic settings saves, backup recovery, runtime wheel orientation/fullscreen settings and launcher scan source controls.
- Added Smart Wizard diagnostic providers, Game Launch Doctor checks, confirmed path repair previews, persisted history and rollback.
- Protected referenced emulators from removal and narrowed asynchronous database updates to relevant columns.
- Distinguished updater network failures from no-update results and added launch/process diagnostics.
- Propagated cancellation through background media downloads and queue shutdown.

### Planned Features

- Cloud save synchronization
- Achievement tracking system
- Social features (friends, game recommendations)
- Mobile companion app
- Linux and macOS support via Avalonia UI

## [1.0.0] - 2025-10-05

### Added
- Initial release of Arcadia Frontend Launcher
- Game Wheel UI with vertical, horizontal, and curved scrolling options
- Direct emulator launching without AutoHotkey scripts
- Steam integration with automatic game detection
- GOG integration with automatic game detection
- Epic Games integration with automatic game detection
- TeknoParrot support with automatic GameProfile generation
- Device detection for steering wheels, lightguns, joysticks, and gamepads
- Automatic media downloading (box art, logos, cart art, video previews)
- GitHub-based auto-update system with changelog display
- Smart Wizard AI assistant for setup and troubleshooting
- Dynamic playlists and smart collections
- Intelligent search with advanced filtering
- Game preview mode with attract feature
- Plugin ecosystem with official SDK
- Smart multiplayer helper
- Dark theme UI
- SQLite-based game database
- Direct3D11 rendering via SharpDX
- Comprehensive configuration system
- Build and deployment scripts

### Core Modules
- **Arcadia.Core**: Game models, database, and launcher
- **Arcadia.UI**: WPF interface with DirectX rendering
- **Arcadia.Emulators**: Emulator integration and management
- **Arcadia.Launchers**: PC launcher integrations (Steam, GOG, Epic, TeknoParrot)
- **Arcadia.Media**: Media scraping and management
- **Arcadia.SmartWizard**: AI assistant for setup and troubleshooting
- **Arcadia.Updater**: GitHub-based auto-update system

### Technical Details
- Built on .NET 8.0 for Windows
- WPF for UI framework
- SharpDX for Direct3D11 rendering
- SQLite for game library management
- Octokit for GitHub integration
- Newtonsoft.Json for JSON parsing

### Documentation
- Comprehensive README with setup instructions
- Architecture documentation
- Configuration guide
- Plugin SDK documentation
- Troubleshooting guide

## [0.9.0] - 2025-09-15 (Beta)

### Added
- Beta release for testing
- Core game wheel functionality
- Basic Steam and GOG integration
- Initial TeknoParrot support

### Known Issues
- Media downloading may be slow on first launch
- Some TeknoParrot profiles may require manual adjustment
- Video previews not yet optimized for all formats

## [0.5.0] - 2025-08-01 (Alpha)

### Added
- Alpha release for internal testing
- Basic UI framework
- Game database implementation
- Initial launcher integration

---

For current implementation status, see [docs/FEATURE_INVENTORY.md](docs/FEATURE_INVENTORY.md).
