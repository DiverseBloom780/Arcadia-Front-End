# Aurora redesign

**Date:** 2026-12-21. **State:** compiled, automated test suite passes. Visual result was not viewed on a running display; do an owner visual review before calling the redesign done.

## What changed

- **New visual identity ("Aurora"):** deep ink backgrounds (`#090D18`), glass panels, violet primary accent (`#8C7BFF`), mint secondary (`#3DE0B4`) and amber highlights. Replaces the old flat cyan-on-black styling.
- **Base theme** (`Source/Arcadia.UI/Themes/DarkTheme.xaml`): palette, brushes and implicit styles for buttons, text boxes, check boxes, combo boxes, lists, tabs, scroll bars, sliders, progress bars and tooltips.
- **Component library** (`Source/Arcadia.UI/Themes/PremiumTheme.xaml`): cards, typography scale, accent/ghost/danger buttons, navigation rail buttons with active state, title bar caption buttons, search pill, badges, key caps and sidebar items. Legacy resource keys are kept so existing views keep working.
- **Main shell** (`Source/Arcadia.UI/MainWindow.xaml`): custom title bar with brand mark, free-forever badge, search pill, clock, scan shortcut and window controls; grouped navigation rail (Play / Tools / System) with active highlight and a no-paywalls card; footer key hints; restyled search and loading overlays. Fullscreen now only toggles window state, so the custom chrome is always used.
- **Tabs and windows:** Game Wheel, Library, Discover, Smart Wizard, LAN Play, Settings, Updater, Emulator Manager and ROM Import views restyled to the new system. All control names, event handlers and behavior are kept.
- **Free-forever signal:** the shell states that themes, couch mode, controller play, automations and screens carry no premium tier, watermark or launch delay.

## Redesigned flow highlights

- **Search:** click the title bar search pill or press F2. Results are card rows; Enter launches the selected game.
- **Library:** search and action toolbar (+ ADD GAME, IMPORT ROMS), a simple filter bar, game list and detail panel. The earlier extra action/import rows and smart-collection controls were later removed after owner feedback.
- **Settings:** category sidebar card, clear section headings and stacked setting cards with the same saved settings.
- **Smart Wizard:** status card with diagnostics, local assistant box and recycling findings list.
- **LAN Play:** readiness catalog restyled; host and join stay disabled until a real adapter exists.

## Verification and gaps

- `dotnet build Arcadia.sln`: 0 warnings, 0 errors.
- `dotnet test Tests/Arcadia.Tests/Arcadia.Tests.csproj -p:Platform=x64`: 89 passed.
- Not checked: WPF rendering at runtime, custom title-bar dragging/resizing on Windows, high-DPI scaling, contrast, focus/keyboard flow, ComboBox popup behavior, D3D11 airspace with the new layout. No application launch was made against owner data.
- Custom window templates can behave differently on older Windows themes; test on the target cabinet and desktop.

## Custom themes

The JSON theme runtime is unchanged. A theme can still set background/accent/text colors, font, wheel layout, artwork placement, layers, media and platform/game overrides. The Aurora palette is the built-in default look.
