# Tracked build-artifact inventory and cleanup proposal

**Inventory date:** 2026-11-28. Generated from `git ls-files`; no tracked file was deleted, untracked or rewritten.

## Summary

| Extension | Tracked count | Typical role |
|---|---:|---|
| `.dll` | 113 | Arcadia outputs, reference assemblies, managed third-party assemblies and native interop payloads |
| `.exe` | 4 | Application/apphost outputs |
| `.pdb` | 53 | Debug symbols |
| **Total** | **170** | All paths are under generated `bin` or `obj` directories: 104 `bin`, 66 `obj` |

This inventory is based on path and extension. It does not establish whether a binary is required by a release, its exact version/provenance, redistribution rights, or whether an old binary matches current source. The tracked output tree currently includes historical .NET 8 builds while source targets .NET 10.

## Categories and proposed handling

| Category | Examples from tracked outputs | Proposed handling |
|---|---|---|
| Arcadia managed outputs | `Arcadia.Core.dll`, `Arcadia.UI`/`Arcadia.dll`, Emulators, Launchers, Media, SmartWizard and Updater assemblies | Generated; rebuild from source for a release. Propose removing from Git only in a separately reviewed cleanup after owner approval. |
| Reference/intermediate assemblies | `obj/**/ref/*.dll`, `refint/*.dll`, generated resource/intermediate outputs | Build intermediates; not release payloads. Same approval-gated cleanup proposal. |
| Third-party managed runtime assemblies | historical `Newtonsoft.Json.dll`, `Octokit.dll`, `SharpDX*.dll`, `EntityFramework*.dll`, `System.Data.SQLite*.dll`, `System.Data.SqlClient.dll` | Re-resolve from pinned packages and review the actual current publish output plus notices/SBOM. Old copies are not authoritative evidence of current dependencies. |
| Native runtime/interoperability files | historical `SQLite.Interop.dll`, `sni.dll` | Verify exact package origin, architecture, license and runtime need for each release. Current Phase 3.6 publish uses `e_sqlite3.dll` via SQLitePCLRaw instead. |
| Executables/apphost | `Arcadia.exe`, `apphost.exe` | Generated host files; rebuild for intended publish target. Do not distribute arbitrary tracked historical output. |
| Debug symbols | `*.pdb` | Keep private for release diagnostics; exclude from public product packages unless intentionally disclosed. Existing tracked PDBs remain untouched pending approval. |

## Proposed cleanup sequence (not executed)

1. Owner approves removal of generated build outputs from version control.
2. Verify each path remains under project `bin`/`obj` and preserve any intentional fixtures or test assets.
3. Remove generated output paths from Git's index in a dedicated reviewable change; `.gitignore` already covers `bin`/`obj`, with additional explicit rules in the current change.
4. Do not rewrite repository history without a separate explicit decision; historical binaries remain in old commits unless history is rewritten.
5. Build/test from a clean checkout and confirm developers can restore all required files from source/package feeds.
6. For release, publish to a dedicated output folder, create an SBOM/notices package, inspect native and managed payloads, and retain private symbols separately.

No cleanup, index removal, history rewrite or bulk deletion was done in Phase 3.6.

## Complete tracked path list

```text
Source/Arcadia.Core/bin/Debug/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Core/bin/Debug/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Core/bin/Release/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Core/bin/Release/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Core/bin/x64/Debug/net8.0-windows/Arcadia.Core.dll
Source/Arcadia.Core/bin/x64/Debug/net8.0-windows/Arcadia.Core.pdb
Source/Arcadia.Core/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Core/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Core/obj/Debug/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Core/obj/Debug/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Core/obj/Debug/net8.0-windows/win-x64/ref/Arcadia.Core.dll
Source/Arcadia.Core/obj/Debug/net8.0-windows/win-x64/refint/Arcadia.Core.dll
Source/Arcadia.Core/obj/Release/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Core/obj/Release/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Core/obj/Release/net8.0-windows/win-x64/ref/Arcadia.Core.dll
Source/Arcadia.Core/obj/Release/net8.0-windows/win-x64/refint/Arcadia.Core.dll
Source/Arcadia.Core/obj/x64/Debug/net8.0-windows/Arcadia.Core.dll
Source/Arcadia.Core/obj/x64/Debug/net8.0-windows/Arcadia.Core.pdb
Source/Arcadia.Core/obj/x64/Debug/net8.0-windows/ref/Arcadia.Core.dll
Source/Arcadia.Core/obj/x64/Debug/net8.0-windows/refint/Arcadia.Core.dll
Source/Arcadia.Core/obj/x64/Debug/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Core/obj/x64/Debug/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Core/obj/x64/Debug/net8.0-windows/win-x64/ref/Arcadia.Core.dll
Source/Arcadia.Core/obj/x64/Debug/net8.0-windows/win-x64/refint/Arcadia.Core.dll
Source/Arcadia.Emulators/bin/Debug/net8.0-windows/Arcadia.Core.dll
Source/Arcadia.Emulators/bin/Debug/net8.0-windows/Arcadia.Core.pdb
Source/Arcadia.Emulators/bin/Debug/net8.0-windows/Arcadia.Emulators.dll
Source/Arcadia.Emulators/bin/Debug/net8.0-windows/Arcadia.Emulators.pdb
Source/Arcadia.Emulators/bin/Release/net8.0-windows/Arcadia.Core.dll
Source/Arcadia.Emulators/bin/Release/net8.0-windows/Arcadia.Core.pdb
Source/Arcadia.Emulators/bin/Release/net8.0-windows/Arcadia.Emulators.dll
Source/Arcadia.Emulators/bin/Release/net8.0-windows/Arcadia.Emulators.pdb
Source/Arcadia.Emulators/obj/Debug/net8.0-windows/Arcadia.Emulators.dll
Source/Arcadia.Emulators/obj/Debug/net8.0-windows/Arcadia.Emulators.pdb
Source/Arcadia.Emulators/obj/Debug/net8.0-windows/ref/Arcadia.Emulators.dll
Source/Arcadia.Emulators/obj/Debug/net8.0-windows/refint/Arcadia.Emulators.dll
Source/Arcadia.Emulators/obj/Release/net8.0-windows/Arcadia.Emulators.dll
Source/Arcadia.Emulators/obj/Release/net8.0-windows/Arcadia.Emulators.pdb
Source/Arcadia.Emulators/obj/Release/net8.0-windows/ref/Arcadia.Emulators.dll
Source/Arcadia.Emulators/obj/Release/net8.0-windows/refint/Arcadia.Emulators.dll
Source/Arcadia.Launchers/bin/Debug/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Launchers/bin/Debug/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Launchers/bin/Debug/net8.0-windows/win-x64/Arcadia.Launchers.dll
Source/Arcadia.Launchers/bin/Debug/net8.0-windows/win-x64/Arcadia.Launchers.pdb
Source/Arcadia.Launchers/bin/Release/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Launchers/bin/Release/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Launchers/bin/Release/net8.0-windows/win-x64/Arcadia.Launchers.dll
Source/Arcadia.Launchers/bin/Release/net8.0-windows/win-x64/Arcadia.Launchers.pdb
Source/Arcadia.Launchers/obj/Debug/net8.0-windows/win-x64/Arcadia.Launchers.dll
Source/Arcadia.Launchers/obj/Debug/net8.0-windows/win-x64/Arcadia.Launchers.pdb
Source/Arcadia.Launchers/obj/Debug/net8.0-windows/win-x64/ref/Arcadia.Launchers.dll
Source/Arcadia.Launchers/obj/Debug/net8.0-windows/win-x64/refint/Arcadia.Launchers.dll
Source/Arcadia.Launchers/obj/Release/net8.0-windows/win-x64/Arcadia.Launchers.dll
Source/Arcadia.Launchers/obj/Release/net8.0-windows/win-x64/Arcadia.Launchers.pdb
Source/Arcadia.Launchers/obj/Release/net8.0-windows/win-x64/ref/Arcadia.Launchers.dll
Source/Arcadia.Launchers/obj/Release/net8.0-windows/win-x64/refint/Arcadia.Launchers.dll
Source/Arcadia.Media/bin/Debug/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Media/bin/Debug/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Media/bin/Debug/net8.0-windows/win-x64/Arcadia.Media.dll
Source/Arcadia.Media/bin/Debug/net8.0-windows/win-x64/Arcadia.Media.pdb
Source/Arcadia.Media/bin/Release/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.Media/bin/Release/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.Media/bin/Release/net8.0-windows/win-x64/Arcadia.Media.dll
Source/Arcadia.Media/bin/Release/net8.0-windows/win-x64/Arcadia.Media.pdb
Source/Arcadia.Media/obj/Debug/net8.0-windows/win-x64/Arcadia.Media.dll
Source/Arcadia.Media/obj/Debug/net8.0-windows/win-x64/Arcadia.Media.pdb
Source/Arcadia.Media/obj/Debug/net8.0-windows/win-x64/ref/Arcadia.Media.dll
Source/Arcadia.Media/obj/Debug/net8.0-windows/win-x64/refint/Arcadia.Media.dll
Source/Arcadia.Media/obj/Release/net8.0-windows/win-x64/Arcadia.Media.dll
Source/Arcadia.Media/obj/Release/net8.0-windows/win-x64/Arcadia.Media.pdb
Source/Arcadia.Media/obj/Release/net8.0-windows/win-x64/ref/Arcadia.Media.dll
Source/Arcadia.Media/obj/Release/net8.0-windows/win-x64/refint/Arcadia.Media.dll
Source/Arcadia.SmartWizard/bin/Debug/net8.0-windows/Arcadia.Core.dll
Source/Arcadia.SmartWizard/bin/Debug/net8.0-windows/Arcadia.Core.pdb
Source/Arcadia.SmartWizard/bin/Debug/net8.0-windows/Arcadia.Media.dll
Source/Arcadia.SmartWizard/bin/Debug/net8.0-windows/Arcadia.Media.pdb
Source/Arcadia.SmartWizard/bin/Debug/net8.0-windows/Arcadia.SmartWizard.dll
Source/Arcadia.SmartWizard/bin/Debug/net8.0-windows/Arcadia.SmartWizard.pdb
Source/Arcadia.SmartWizard/bin/Release/net8.0-windows/Arcadia.Core.dll
Source/Arcadia.SmartWizard/bin/Release/net8.0-windows/Arcadia.Core.pdb
Source/Arcadia.SmartWizard/bin/Release/net8.0-windows/Arcadia.Media.dll
Source/Arcadia.SmartWizard/bin/Release/net8.0-windows/Arcadia.Media.pdb
Source/Arcadia.SmartWizard/bin/Release/net8.0-windows/Arcadia.SmartWizard.dll
Source/Arcadia.SmartWizard/bin/Release/net8.0-windows/Arcadia.SmartWizard.pdb
Source/Arcadia.SmartWizard/obj/Debug/net8.0-windows/Arcadia.SmartWizard.dll
Source/Arcadia.SmartWizard/obj/Debug/net8.0-windows/Arcadia.SmartWizard.pdb
Source/Arcadia.SmartWizard/obj/Debug/net8.0-windows/ref/Arcadia.SmartWizard.dll
Source/Arcadia.SmartWizard/obj/Debug/net8.0-windows/refint/Arcadia.SmartWizard.dll
Source/Arcadia.SmartWizard/obj/Release/net8.0-windows/Arcadia.SmartWizard.dll
Source/Arcadia.SmartWizard/obj/Release/net8.0-windows/Arcadia.SmartWizard.pdb
Source/Arcadia.SmartWizard/obj/Release/net8.0-windows/ref/Arcadia.SmartWizard.dll
Source/Arcadia.SmartWizard/obj/Release/net8.0-windows/refint/Arcadia.SmartWizard.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.exe
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.Launchers.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.Launchers.pdb
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.Media.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.Media.pdb
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.pdb
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.SmartWizard.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.SmartWizard.pdb
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.Updater.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Arcadia.Updater.pdb
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/EntityFramework.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/EntityFramework.SqlServer.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Newtonsoft.Json.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/Octokit.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/SharpDX.Direct3D11.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/SharpDX.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/SharpDX.DXGI.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/SharpDX.Mathematics.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/SharpDX.XInput.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/sni.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/SQLite.Interop.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/System.Data.SqlClient.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/System.Data.SQLite.dll
Source/Arcadia.UI/bin/Release/net8.0-windows/win-x64/System.Data.SQLite.EF6.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Core.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Core.pdb
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.exe
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Launchers.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Launchers.pdb
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Media.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Media.pdb
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.pdb
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.SmartWizard.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.SmartWizard.pdb
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Updater.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Arcadia.Updater.pdb
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/EntityFramework.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/EntityFramework.SqlServer.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Newtonsoft.Json.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/Octokit.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/SharpDX.Direct3D11.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/SharpDX.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/SharpDX.DXGI.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/SharpDX.Mathematics.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/SharpDX.XInput.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/sni.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/SQLite.Interop.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/System.Data.SqlClient.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/System.Data.SQLite.dll
Source/Arcadia.UI/bin/x64/Debug/net8.0-windows/win-x64/System.Data.SQLite.EF6.dll
Source/Arcadia.UI/obj/Release/net8.0-windows/win-x64/apphost.exe
Source/Arcadia.UI/obj/Release/net8.0-windows/win-x64/Arcadia.dll
Source/Arcadia.UI/obj/Release/net8.0-windows/win-x64/Arcadia.pdb
Source/Arcadia.UI/obj/Release/net8.0-windows/win-x64/ref/Arcadia.dll
Source/Arcadia.UI/obj/Release/net8.0-windows/win-x64/refint/Arcadia.dll
Source/Arcadia.UI/obj/x64/Debug/net8.0-windows/win-x64/apphost.exe
Source/Arcadia.UI/obj/x64/Debug/net8.0-windows/win-x64/Arcadia.dll
Source/Arcadia.UI/obj/x64/Debug/net8.0-windows/win-x64/Arcadia.pdb
Source/Arcadia.UI/obj/x64/Debug/net8.0-windows/win-x64/ref/Arcadia.dll
Source/Arcadia.UI/obj/x64/Debug/net8.0-windows/win-x64/refint/Arcadia.dll
Source/Arcadia.Updater/bin/Debug/net8.0-windows/Arcadia.Core.dll
Source/Arcadia.Updater/bin/Debug/net8.0-windows/Arcadia.Core.pdb
Source/Arcadia.Updater/bin/Debug/net8.0-windows/win-x64/Arcadia.Updater.dll
Source/Arcadia.Updater/bin/Debug/net8.0-windows/win-x64/Arcadia.Updater.pdb
Source/Arcadia.Updater/bin/Release/net8.0-windows/win-x64/Arcadia.Updater.dll
Source/Arcadia.Updater/bin/Release/net8.0-windows/win-x64/Arcadia.Updater.pdb
Source/Arcadia.Updater/obj/Debug/net8.0-windows/win-x64/Arcadia.Updater.dll
Source/Arcadia.Updater/obj/Debug/net8.0-windows/win-x64/Arcadia.Updater.pdb
Source/Arcadia.Updater/obj/Debug/net8.0-windows/win-x64/ref/Arcadia.Updater.dll
Source/Arcadia.Updater/obj/Debug/net8.0-windows/win-x64/refint/Arcadia.Updater.dll
Source/Arcadia.Updater/obj/Release/net8.0-windows/win-x64/Arcadia.Updater.dll
Source/Arcadia.Updater/obj/Release/net8.0-windows/win-x64/Arcadia.Updater.pdb
Source/Arcadia.Updater/obj/Release/net8.0-windows/win-x64/ref/Arcadia.Updater.dll
Source/Arcadia.Updater/obj/Release/net8.0-windows/win-x64/refint/Arcadia.Updater.dll
```
