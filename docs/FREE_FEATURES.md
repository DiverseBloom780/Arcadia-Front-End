# Free feature parity

**Goal:** every feature that competing frontends put behind a paywall is free in Arcadia. Arcadia does not copy their code, assets, themes or branding. Each feature here is an original Arcadia implementation of a common frontend capability.

**Checked:** 2026-12-21. Competitor feature splits are based on public vendor pages and pricing tables; re-check them before quoting prices or plan names. Status words follow [the roadmap vocabulary](ROADMAP.md).

## Why this page exists

- LaunchBox Premium adds Big Box, custom themes/colors/fonts, controller automation, pause screens, startup/shutdown screens, second-screen marquee, platform theme videos, 3D models, custom fields and saved filters.
- HyperSpin Platinum removes the 10-system cap, watermark, startup/launch waits, and adds profiles, attract mode, intro/outro videos and HyperTheme sharing.
- Arcadia charges nothing. There is no premium tier, license check, feature counter, watermark or forced wait.

## Feature matrix

| Capability | Paywall in other frontends | Arcadia status | Evidence / notes |
|---|---|---|---|
| Full-screen couch / TV interface with gamepad | LaunchBox: Big Box is Premium | Implemented; compiled; input automated-tested; runtime UI unverified | New Aurora shell plus the full-screen game wheel work with keyboard, XInput and DirectInput. No session limit or trial timer. |
| Custom themes, colors, fonts, overrides | LaunchBox: Premium | Implemented; compiled; automated-tested; visuals unverified | Schema-1 JSON theme runtime with inheritance, platform/game overrides and preview/revert, plus the new built-in Aurora design system. |
| Attract mode / screensaver | HyperSpin: Platinum | Implemented; compiled; policy automated-tested; playback unverified | Idle timer cycles the wheel and never launches a game. |
| Unlimited systems and collections | HyperSpin: free tier capped at 10 wheel entries | Implemented | No cap, counter or license gate exists in the code. |
| No watermark, no startup or launch delay | HyperSpin: free tier shows watermark and 8-second waits | Implemented | No watermark or wait logic exists. |
| Smart collections and saved views | LaunchBox: saved filters are Premium | Implemented in part; compiled; automated-tested; UI unverified | Smart-collection storage/evaluator, favorites, recent view and filters exist. The Library screen exposes Favorites and Recently played filters; smart-collection save controls were removed from the Library after owner feedback. |
| Metadata editing, tags, collections, per-game emulator profiles | LaunchBox: custom fields are Premium | Implemented in part | Metadata editing, tags and per-game profiles exist. User-defined custom fields are proposed. |
| Startup / shutdown / launch screens | LaunchBox: Premium | Proposed | Planned as themeable, skippable launch and exit screens. |
| Pause screens | LaunchBox: Premium | Proposed | Needs emulator save-state contracts first. |
| Controller automation (background gamepad actions) | LaunchBox: Premium | Proposed | The logical input layer exists; automatic emulator actions are not built. |
| Second-screen marquee | LaunchBox: Premium; HyperSpin add-on | Proposed | Needs a multi-window display model. |
| Intro / outro videos | HyperSpin: Platinum | Proposed | Theme background video exists; startup/exit videos are planned. |
| User profiles | HyperSpin: Platinum | Proposed | Single local profile today. |
| Theme creation and sharing tool | HyperSpin: HyperTheme | Proposed | Theme JSON is human-editable now; a visual editor is planned. |
| Per-title video themes and artwork downloader | LaunchBox: Premium (theme videos, media downloads) | Implemented; compiled; automated-tested; per-title playback and live libretro/PlayStation Store/Steam store service downloads observed in temporary test-mode root | Library sets or downloads a video theme per title, and DOWNLOAD ARTWORK fills missing box art, fan art, logo and video theme. Keyless sources: libretro thumbnails for common consoles, Steam store images, logo and microtrailers with strict name matching, the public PlayStation Store for PS4/PS5 box art, fan art and preview videos (title ID or strict name search), and GOG for GOG titles. ScreenScraper is optional and needs developer credentials issued by ScreenScraper; its errors now show the service response. The Game Wheel uses the title video theme as its animated background. |
| Platform-wide theme video downloader and 3D models | LaunchBox: Premium | Proposed | Not started. Per-title video themes and artwork download are listed above. |

## Design rules for parity work

1. Keep every parity feature free and local by default. Do not add license checks, watermarks, trial timers, system caps or "premium" flags.
2. Build original parsers, renderers and workflows. Do not bundle or copy competitor code, themes, databases, artwork or trademarked assets.
3. Keep imported competitor names only as file-format labels with clear, factual wording.
4. Label each feature with the roadmap status vocabulary. A compiled feature is not runtime-verified.
5. Users supply their own legally obtained games and media. Arcadia does not ship games, firmware or keys.

## Next parity work

- Startup/shutdown/launch screens with cancel and theme hooks.
- Custom fields for games with filters that use them.
- User profiles and per-profile saves/settings.
- Visual theme editor for the schema-1 theme format.
- Pause/exit controller automation once emulator save-state contracts exist.

See [the redesign notes](REDESIGN.md), [the feature inventory](FEATURE_INVENTORY.md) and [the roadmap](ROADMAP.md).
