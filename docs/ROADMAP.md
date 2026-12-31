# Arcadia roadmap

Status reflects the source and tests in this checkout. Proposed work is not a delivery promise.

## Phase 1 — Core library infrastructure

**Implemented and automated-tested:** reusable launcher scanning and ROM import services, persistent emulator records, duplicate checks, background media queue, non-destructive discovery inserts and launch argument handling. See `CHANGELOG.md` and the feature inventory.

**Remaining verification:** exercise installed launcher discovery and real emulator/game launching on an owner-approved Windows setup; scanner cancellation cannot interrupt an already-running synchronous launcher scanner.

## Phase 2 — Reliability, configuration and Smart Wizard

**Implemented and automated-tested:** atomic settings save and invalid-file backup recovery, runtime wheel orientation/fullscreen settings, launcher source toggles, SQLite integrity diagnostics, provider-style Smart Wizard diagnostics, confirmed preview-based path repair and rollback, emulator removal protection, explicit updater failures, launch error/process logging, and cancellation-aware background media.

**Remaining work:** audit and wire the persisted settings that remain unused, verify process exit reporting on real game processes, and run UI/repair workflows interactively with owner data.

## Phase 3 — Integration, validation and expansion

**Implemented/automated-tested:** modular multiplayer provider/session contracts, connection/capability models, Smart Wizard readiness check and mock-provider tests. The performance runner now exercises fresh 5k, 25k and 100k synthetic databases. There is still no vendor adapter, actual LAN traffic, Arcadia lobby UI, public/private community discovery, public relay or verified physical-console connectivity.

## Phase 3.7 — Performance and reliability

**Database-only measured:** See [repeatable results and environment](TESTING.md#automated-checks). The synthetic database import/read/search path is measured separately from UI behavior. Scan/import duplicate identity checks were consolidated into one per-transaction set and reusable parameterized insert command without a schema change.

**Remaining:** measure WPF startup to usable library, wheel responsiveness/frame-time/FPS, CPU/GPU/RAM during artwork and video, controller input latency and clean shutdown. `GetAllGames` and Smart Wizard diagnostic data still materialize the full collection; result row visuals now use WPF recycling virtualization but have not been runtime-profiled. Run interactive tests on the owner's Windows cabinet/controller setup before setting targets.

## Phase 4.0 — Smart Wizard expansion

**Existing foundation:** provider-based local diagnostics, asynchronous aggregation with progress/cancel, Game Launch Doctor checks, path and media-reference repair preview/history/rollback, field-scoped emulator-config repair with backup/history/rollback, TeknoParrot XML/GamePath checks, hardware and input-binding checks and multiplayer readiness diagnostics. Per-game emulator profiles are stored additively.

**Next:** run the repair, assistant and device diagnostics interactively on owner hardware. Deeper arcade-device validation and external emulator-file repair remain opt-in and out of scope until owner samples and explicit confirmation exist. The local assistant is a deterministic command interpreter, not an AI authority.

## Phase 4.1 — Arcadia LAN Play

**Existing foundation:** `Arcadia.Multiplayer` provider and session contracts with mocks, a read-only provider catalog/detector and a LAN Play tab. See [technology and compatibility research](LAN_PLAY.md).

**Implemented:** `XemuNetworkProvider` is registered with Smart Wizard; it finds a configured xemu executable, checks its working directory and required files, reports file/configured version when available, and returns `Unknown` for per-game compatibility while listing the required System Link/revision/network checks. The LAN Play tab shows provider status and compatibility; host/join are disabled. It does not start xemu or modify network settings.

**Next:** owner confirms xemu/physical Xbox/game availability, then performs the upstream documented wired bridge proof of concept. Only after that should Arcadia add a user-invoked native xemu launch/status action. Defer tunnel management, firewall edits, Arcadia lobbies and relay services.

## Phase 4.2 — Frontend experience

**Implemented in source, runtime unverified:** opt-in Direct3D11 wheel, bounded texture cache, WPF fallback and 11-card WPF window. D3D remains disabled by default. Compare against the existing WPF wheel under the same hardware and library before considering dependency replacement. The Aurora redesign (2026-12-21) replaces the visual system and main shell; see [Redesign notes](REDESIGN.md).

**Implemented since the last audit:** unload disposal, animation-speed application and a popup renderer status that avoids WindowsFormsHost airspace. Schema-1 theme runtime with safe inheritance/fallback and platform/game overrides; selected-game video preview with idle/attract timing and image fallback; logical keyboard/XInput/read-only DirectInput bindings with dead zones and repeat control.

**Next:** owner-assisted frame-time/input/fallback/leak tests; visual theme review; video decode/airspace/cancellation review; DirectInput wheel/lightgun/pedal tests; high-DPI/multi-monitor and low-end cabinet validation. Attract mode must remain non-launching. Review maintained Direct3D dependencies before an approved migration; SharpDX is archived and remains for compatibility.

## Phase 4.3 — Advanced library

**Implemented in source, automated-tested:** additive `EmulatorProfileId`, `Playlists` and `PlaylistGames`; per-game emulator-profile templates; favorites and recent views; filters; smart-collection storage/evaluator; metadata editing; duplicate review service with a JSON backup. Existing rows and schema remain readable. The Library screen was simplified at owner request: it shows search, Add Game, Import ROMs, Platform/Genre/Favorites/Recently played filters, list and details; the unrequested LaunchBox/HyperSpin importer code and tests were removed.

**Next:** owner-assisted Library review (metadata editor, favorite toggle, launch) and duplicate-service checks.

## Phase 4.4 — Free feature parity

**Goal:** every feature competing frontends put behind a paywall is free in Arcadia, built from original Arcadia work only. See [Free feature parity](FREE_FEATURES.md).

**Implemented or existing:** free theme runtime with overrides, full-screen gamepad-capable wheel shell, attract mode, smart-collection storage/evaluator, metadata editing, per-game profiles, unlimited systems, no watermark and no launch delay.

**Proposed:** startup/shutdown/launch screens, pause screens, controller automation, second-screen marquee, intro/outro videos, user profiles, custom fields and a visual theme editor.

## Phase 4.5 — Systems hub

**Implemented in source; automated-tested with mocked HTTP and temporary folders; grid and tile selection observed in an isolated test-mode profile (see Phase 4.6):** a Systems tab with a card grid and library-based emulator recommendation and reasons, portable Windows x64 downloads from GitHub/GitLab release assets (SharpEmu and KytyPS5 for PS5, shadPS4 for PS4, PPSSPP, xemu, melonDS), explicit click-only downloads with host allowlist, size check and zip-slip protection, registration in Emulator Manager, and per-system title folders with baseline snapshots that report newly added library titles and folder files. Also fixed the Settings tab crash caused by `CategoryTitle` being null during XAML load; a WPF layout smoke test covers Settings categories and Systems tab construction.

**Next:** owner-assisted Systems tab run (recommendation display, real download, folder picker, new-title check), visual review, and a check of the SharpEmu GitLab mirror once it publishes release assets. Recommendations are heuristic and must not be presented as per-title compatibility guarantees. Live release asset names were verified through the GitHub API on 2026-12-21; no Arcadia download was performed in a running app.

## Phase 4.6 — Workspace menus and Library detail fix

**Implemented and automated-tested; observed in an isolated test-mode profile:** Systems card grid with original code-drawn banners/glyphs and tile detail panel; Wheel Manager with persisted order/Show switches (`wheel-config.json`) that controls Game Wheel visibility and Systems order; Platforms page with emulator record editing, per-platform notes (`platform-config.json`) and confirmed emulator assignment to titles; Plugins page for the 7 built-in connectors and tools with switches mapped to real scan settings; read-only Play Stats page. The Library detail pane now shows selected-game details, clears stale details after filtering, enables/disables actions correctly and offers confirmed REMOVE FROM LIBRARY (library row and playlist links only; files stay). PlayStation `eboot.bin` titles use the `PARAM.SFO` or game folder name in the library, ROM import and Systems folder checks, and generic existing titles are repaired on startup. The Library screen was simplified to search, Add Game, Import ROMs, simple filters, list and details after owner feedback; extra action/import rows and LaunchBox/HyperSpin import code were removed.

**Next:** owner-assisted review of the Library metadata/favorite flows and the new menus against the owner library; exercise emulator-field save, assign-to-titles confirmation, emulator downloads and a plugin-driven rescan. There is no remote plugin marketplace; that remains out of scope.

## Phase 4.7 — Installer, releases and updates

**Implemented, compiled and automated-tested; installer, uninstall and setup window observed on temporary folders (2026-12-29):** a per-user WinForms setup (`Tools/Arcadia.Installer`, `Source/Arcadia.Setup`) that embeds the published single-file `Arcadia.exe`, installs under `%LocalAppData%\Programs\Arcadia`, creates shortcuts and an HKCU uninstall entry, backs up the previous executable and keeps `%AppData%\Arcadia` user data. `Arcadia.exe --uninstall` removes program files, shortcuts and the uninstall entry. `build-installer.ps1` produces `dist/ArcadiaSetup-<version>.exe` and a `.sha256` file. `.github/workflows/release.yml` runs the tests, builds the setup and publishes release `v<version>` on every push to `main` (first version 1.1.0, then patch increments). The Updater tab and startup prompt download the release setup, verify its SHA-256 and run setup silently with `--wait-for`/`--relaunch`. A GitHub token (Settings or `ARCADIA_GITHUB_TOKEN`) is required while the repository is private. Push `a4675e9` ran the workflow successfully and published release `v1.1.0` (setup 124,225,194 bytes + `.sha256`); a live check with the owner token then downloaded and checksum-verified that release's setup. The first live download showed that release page URLs return 404 for the private repository with the OAuth token; the updater now uses GitHub API asset URLs. See [Release and updates](RELEASE_AND_UPDATES.md).

**Next:** run one complete live update from a published release inside the running app, sign the setup executable if a certificate is available, and decide whether the repository stays private.

## Competitive focus

Current strengths are a native Windows/WPF approach, launcher/ROM import, persistent emulator config, owner-authored Smart Wizard repair workflow, additive per-game profiles/smart collections and a multiplayer provider seam. Theme runtime, video/attract policy and logical input bindings now exist but remain runtime-unverified. Gaps against current HyperSpin/LaunchBox documentation remain in broad theme/media ecosystem, theme authoring, polished controller-only setup/menus, large-library pagination/virtualization, verified video presentation and real multiplayer adapters. See current official [HyperSpin documentation](https://docs.hyperspin-fe.com/docs/hyperspin/using-hyperspin/) and [LaunchBox feature site](https://www.launchbox-app.com/); the comparison is feature-oriented and does not claim competitor benchmark superiority.

## Completion vocabulary

- **Implemented:** source code exists.
- **Compiled:** solution build succeeded.
- **Automated-tested:** a test exercises the behavior.
- **Runtime-verified:** the behavior was observed in the application or against real external software/hardware.
- **Proposed:** documented direction only.
