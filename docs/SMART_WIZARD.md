# Smart Wizard architecture

Smart Wizard lives in `Source/Arcadia.SmartWizard`. It is an extensible diagnostics/repair surface, not an AI service or a promise of automatic repair.

## Diagnostic contracts

- `IDiagnosticProvider` handles local synchronous checks.
- `IAsyncDiagnosticProvider` supports checks that query asynchronous services, including multiplayer provider readiness.
- A `DiagnosticResult` carries a stable ID, provider, severity, affected item, explanation, proposed repair, optional game ID, optional repair target and `SupportsAutomaticRepair` flag.
- `SmartWizardService` aggregates provider results and converts only supported actions into enabled UI actions. Provider exceptions become explicit diagnostic errors.

Current local checks cover missing game files, disconnected drive roots where detectable, emulator executable and working-directory paths, required user-supplied emulator files, launch IDs/arguments, missing media files, duplicate title/platform entries, settings load recovery and SQLite integrity. `EmulatorConfigDiagnosticProvider` checks duplicate names/paths, missing platforms/extensions, unmatched template quotes, BIOS/firmware files and current emulator records rather than stale game executable values. `TeknoParrotDiagnosticProvider` parses profile XML, checks `GameName` and validates `GamePath`/`ExecutablePath` values when present. `HardwareDiagnosticProvider` reports low memory/CPU/storage and a missing XInput controller for multiplayer libraries. `InputDiagnosticProvider` validates enabled devices, binding conflicts, connected XInput state and configured DirectInput bindings. `GameLaunchDoctor.Diagnose` filters the launch-related findings for one game. A clean check is not a successful-playability guarantee and process creation is not proof of gameplay.

The network check in `NetworkDiagnosticProvider` queries providers registered with `MultiplayerService`. The WPF shell registers `XemuNetworkProvider`, which detects an xemu executable already configured by the user and reports readiness plus conservative per-game requirements. It does not configure an adapter or emit packets. Other provider contracts remain mock-only.

## Execution and scale audit

- `SmartWizardTab.LoadSuggestions` calls `GetSuggestionsAsync`; `SmartWizardService.DiagnoseAsync` moves full-library loading and synchronous providers onto worker tasks and awaits asynchronous providers. This avoids the normal tab's direct UI-thread scan path.
- Cancellation is passed through `DiagnoseAsync` and checked between providers; providers that implement only `IDiagnosticProvider` cannot be interrupted while their diagnostic call is running. The WPF tab exposes progress and a cancel action.
- A single `DiagnosticContext` holds a materialized `GetAllGames()` result, then results are materialized into a list. This costs memory proportional to library and findings.
- `SmartWizardTab.xaml` uses a recycling `VirtualizingStackPanel` in a `ListBox` so off-screen result row visuals can be recycled. This is source-compiled but has not been interactively profiled; diagnostics and result data are still fully materialized, so memory and diagnostic work remain proportional to library size.
- `Diagnose()` and `DiagnoseGame()` are synchronous public APIs and must not be called from the WPF dispatcher for large libraries.

## Implemented checks versus missing providers

| Check area | Current evidence | Missing work |
|---|---|---|
| Game/ROM path and launch config | File/path existence, launch type requirements and unmatched quote detection | Emulator-specific argument syntax validation, process/gameplay validation |
| Emulator executable, work directory and required file | Configured paths checked; missing BIOS/required file reported; duplicate names/paths, missing platforms/extensions, unmatched template quotes and stale current-record data checked; field-scoped repair preview/backup/history/rollback exists | External emulator-file repair and hash validation require separate confirmation |
| Media | Box art/fan art/logo references checked; missing files and duplicate title/platform entries reported | Metadata source validation, safe replacement/copy, video playback check |
| Storage | Missing root drive may be labeled disconnected; low system-drive space reported | Volume identity/remount guidance and removable-device diagnostics |
| TeknoParrot | Profile path, XML, `GameName` and `GamePath`/`ExecutablePath` values checked | Supported profile/game checks and a reversible repair |
| Controller and arcade hardware | XInput presence and input binding/device diagnostics exist; DirectInput devices are enumerated read-only | Physical wheel/lightgun/arcade interface tests and latency measurement |
| Network | Registered multiplayer provider status; read-only LAN catalog/detection | No LAN packet, firewall, adapter or latency test |
| Hardware/performance | CPU, memory and system-storage checks; graphics policy reads reported GPU memory for render budget | Measured target validation or hardware benchmark |
| Configuration/database | Settings parse/recovery signal and SQLite `integrity_check` | Repair action validation, schema-version report and lock/contention diagnosis |

Repair history and rollback cover game launch-path edits, media-reference clearing and field-scoped emulator-config changes. Emulator repair previews before/after values only for selected fields, validates the current emulator record, writes a backup under `SmartWizard/Repairs/Emulators`, applies with a stale-data guard and can roll back only while the current value still matches. It never rewrites the whole emulator JSON and never edits external emulator files. `ApplyFix` may request metadata download, but metadata work is not a general reversible repair; UI text must reflect its actual result. The local assistant is a deterministic command interpreter; it makes no network or AI calls and cannot change data.

## Safe path repair

1. A user chooses a search folder.
2. Candidate files with matching extension are ranked using the old filename and title terms.
3. The user selects one match and reviews current/proposed paths.
4. Explicit confirmation is required.
5. Arcadia persists the previous path in repair history before updating the one SQLite path column.
6. Repair History can roll back only while the current value still equals that repair's new value.

Repairs never delete/move game files and never pick an ambiguous candidate automatically. If DB update fails after history is written, the history append is removed.

## Media-reference repair

1. A missing fan-art or logo reference produces a `missing-media` finding with a `RepairTarget` column.
2. The user reviews the current value and confirms clearing it.
3. Arcadia records the previous value in repair history before updating one media column.
4. Rollback restores the previous value only while the current value still matches the cleared value.

## Local assistant

`SmartWizardAssistant` interprets deterministic phrases such as `fix xemu`, `scan emulators`, `BIOS missing`, `cover art`, `missing game files`, `emulators`, `TeknoParrot`, `duplicates`, `controllers`, `LAN Play`, `repair history`, `priority` and `why won't <game> launch`. It filters the current findings and returns a short explanation or repair option. It does not call a model, network service or repair action.

## Adding a provider

Implement a narrow `IDiagnosticProvider` or `IAsyncDiagnosticProvider`, return structured results and include tests for normal, error and cancellation paths. Automatic repair should be advertised only when the provider implements a real reversible repair. Do not log private paths or credentials unnecessarily.
