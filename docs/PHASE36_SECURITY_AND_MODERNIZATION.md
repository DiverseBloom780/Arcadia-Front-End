# Phase 3.6 — Security Remediation and Platform Modernization

**Review date:** 2026-11-28  
**Scope:** Local implementation and verification. No commit, push, publication, license change, signing key, installer, updater mechanism, or tracked-output cleanup was performed.

## Outcome

The solution and tests now target .NET 10 Windows. The SQLite access layer uses `Microsoft.Data.Sqlite` 10.0.15 while retaining ordinary SQLite database files and the existing schema. .NET 10 is an active LTS release with support through November 14, 2028; keep the runtime on current servicing patches. [Microsoft .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) [NuGet package](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.15). The complete solution built with zero warnings/errors, all 23 automated tests passed, the fresh NuGet vulnerability scan returned no findings, and a framework-dependent Windows x64 publish succeeded in an isolated working copy.

These checks establish compilation, tested service behavior and a publishable artifact. They do **not** establish interactive WPF, Direct3D11, controller, game-launch, or hardware compatibility at runtime. Those require owner-assisted testing on the target Windows machine.

## Recovery and baseline

- Reviewed `AGENTS.md`, the test guide and current Phase 1–3 documentation. Captured the original worktree state in a recovery archive outside the repository and made an isolated baseline copy before edits. Existing uncommitted changes and unrelated untracked files were retained.
- Baseline used .NET 8: `dotnet build Arcadia.sln --no-restore` succeeded with 0 warnings/errors; 23 tests passed.
- All restore/build/test/publish work for this phase ran in disposable copies outside the source tree so tracked `bin`/`obj` files were not rewritten. Recovery archives and copies are under the current user's Local Temp directory; they are local recovery material, not project deliverables.
- The owner database at `%APPDATA%\Arcadia\games.db` was not opened for write. A uniquely named copy was made for compatibility checks. That copy passed `PRAGMA integrity_check`, retained game/emulator rows, and passed a synthetic insert/delete round trip. The original file hash was unchanged.

## Dependency vulnerability remediation

Baseline `dotnet list Arcadia.sln package --vulnerable --include-transitive --no-restore` identified these resolved graph findings:

| Package / version | Advisory and severity | Parent path observed | Remediation and result |
|---|---|---|---|
| `System.Drawing.Common` 4.7.0 | GHSA-rxg9-xrhp-64gj — Critical | `System.Data.SQLite 1.0.119` → `System.Data.SQLite.EF6` → EntityFramework 6.4.4 / legacy SQLite assets | Replaced the SQLite provider, removing this old EF6 closure from current restore/publish output. |
| `System.Data.SqlClient` 4.8.1 | GHSA-98g6-xh36-x2p7 — High; GHSA-8g2p-5pqh-5jmc — Moderate | `System.Data.SQLite 1.0.119` → `System.Data.SQLite.EF6` → EntityFramework 6.4.4 | Same provider change. `System.Data.SqlClient.dll` and `sni.dll` are absent from the inspected current publish. |
| `System.Net.Http` 4.3.0 | GHSA-7jgj-8wvc-jh57 — High | Legacy `NETStandard.Library 1.6.1` compatibility closure associated with the .NET 8 target and older test dependency graph (SharpDX / xUnit) | Retargeted all projects/tests to .NET 10. Fresh graph has no `System.Net.Http` dependency path; assembly absent from publish. |
| `System.Text.RegularExpressions` 4.3.0 | GHSA-cmhx-cq75-c4mj — High | Legacy `NETStandard.Library 1.6.1` compatibility closure associated with the .NET 8 target and older test dependency graph (SharpDX / xUnit) | Retargeted all projects/tests to .NET 10. Fresh graph has no dependency path; assembly absent from publish. |

A fresh `dotnet list Arcadia.sln package --vulnerable --include-transitive --no-restore` after migration reported no vulnerable packages for any solution project. This is the NuGet advisory database's result for the restored graph on the review date; it is not a general guarantee that all code or manually copied files are vulnerability-free. The inspected publish also contained none of the four flagged assemblies, Entity Framework assemblies, `System.Data.SQLite*`, `SQLite.Interop.dll`, or `sni.dll`.

No security warning was suppressed. The existing project-level `NETSDK1202` suppressions were removed. An unnecessary explicit `Microsoft.Win32.Registry` package reference was also removed after SDK restore identified it as redundant.

## .NET 10 migration

All nine application and test project files now target `net10.0-windows`; WPF and project boundaries were retained. The environment has .NET 10 SDK/runtime and Windows Desktop runtime installed. Restore and Release publish succeeded; no dependency incompatibility blocked the migration.

Verification performed:

- Full solution build: succeeded, 0 warnings, 0 errors.
- Automated suite: 23 passed, 0 failed, 0 skipped.
- Release `win-x64` framework-dependent publish: succeeded. Runtime config targets .NET 10 and Windows Desktop 10; users will need that runtime unless a separately reviewed self-contained distribution is chosen.
- SQLite native provider loaded through automated tests and copied-database checks.

Not runtime-verified: WPF launch/visual behavior, actual SharpDX/Direct3D11 device initialization, controller enumeration/input, high-DPI or multi-monitor behavior, and launching a real game. No renderer files were changed. Serialization/settings behavior received source/build coverage, not an interactive migration test.

## SQLite provider and data compatibility

`Arcadia.Core` now references `Microsoft.Data.Sqlite` 10.0.15. `GameDatabase` retains the existing table definitions, SQL operations, parameterization and transaction boundaries. The connection string has an explicit five-second default timeout, preserving a bounded lock wait. Existing 100-record import/scan batching and duplicate protections remain. No schema migration or data-format conversion was introduced.

Tests were updated to use the new provider; test temporary-directory cleanup clears its connection pool before deleting files. Existing legacy-schema tests and the isolated copy of the owner's DB passed. The actual database remained byte-for-byte unchanged. These checks establish SQLite file compatibility for the exercised schema and operations, not every possible historical or damaged database.

### Synthetic 5,000-row comparison

| Run | Runtime/provider | Batch seed | First load | Warm load | Search | Managed-memory delta | Working-set delta |
|---|---|---:|---:|---:|---:|---:|---:|
| Prior baseline | .NET 8 / System.Data.SQLite | 1,565 ms | 47 ms | 43 ms | 5 ms | 5,063,832 B | 1,204,224 B |
| Phase 3.6 final run | .NET 10 / Microsoft.Data.Sqlite | 2,314 ms | 78 ms | 73 ms | 4 ms | 5,063,832 B | 1,028,096 B |

These are one-run measurements on the available machine, with provider and runtime changed together. The new run is slower for seeding and reads, and faster for this search sample; no causal attribution or statistical performance conclusion is warranted. Both seeding runs are much faster than the previous per-row setup (about 48 seconds). The comparison excludes WPF startup, disk-cold behavior, media, animation, controller work and real user libraries.

## Repository hygiene and settings

Exactly **170 tracked** `.dll`, `.exe` and `.pdb` paths were inventoried: 113 DLLs, 4 EXEs and 53 PDBs. All 170 are below generated `bin`/`obj` trees (104 `bin`, 66 `obj`). They include Arcadia assemblies, reference assemblies, apphost files, debug symbols and copies of third-party dependencies. This inventory is not proof every tracked binary is a release payload or that each binary's provenance/version is verified. The complete path list and proposed cleanup categories are in [the repository artifact inventory](REPOSITORY_ARTIFACT_INVENTORY.md).

No tracked binaries were removed, untracked, or rewritten. Existing ignore rules already cover `bin`, `obj`, `.vs` and common output folders; `.gitignore` now also explicitly excludes root `/settings.json`, `**/artifacts/`, `**/TestResults/` and `*.p12`. Ignore rules do not remove already tracked files. Cleanup should be a separately reviewed source-control change after the owner approves removing generated outputs from Git.

The settings audit checked property names and whether credential-like fields were populated; values were not included in this report. The local root `settings.json` is untracked and was left unchanged. The tracked `Source/Arcadia.UI/settings.json` template had three absolute TeknoParrot paths cleared so the sample no longer exposes machine-specific locations. No nonempty credential-like value was detected in either inspected settings file. Recheck secrets and paths before any future publication.

## Third-party licensing and proprietary-source boundary

The provider change replaces the prior `System.Data.SQLite`/EF6 package chain with `Microsoft.Data.Sqlite` (MIT) and SQLitePCLRaw (Apache-2.0), with the native SQLite core under its public-domain dedication. Preserve the applicable package notices and generate a release SBOM/notice bundle from the exact resolved production graph and publish output. [SQLitePCLRaw license](https://github.com/ericsink/SQLitePCL.raw). This report is an engineering inventory, not legal advice.

Other relevant production components include Newtonsoft.Json (MIT), Octokit (MIT), and SharpDX (MIT; upstream archived). Test-only xUnit tooling is not a product dependency. The current resolved package graph showed no GPL/AGPL/LGPL dependency, but manually copied files, assets, Windows runtime terms and future additions need a release-specific review. See [the IP/dependency audit](INTELLECTUAL_PROPERTY_AUDIT.md).

The untracked root `LICENSE` and project license conflict remain untouched and unresolved. No license was applied, no source was published, and no push occurred. Phase 3.6 preserves the existing Smart Wizard/LAN Play boundaries and does not begin Phase 4 rendering work.

## Release protection and updater

Current updater code queries GitHub release metadata and exposes the first asset's browser URL. The UI opens that URL; it does not download, install, or cryptographically verify an update. Therefore there is no update authenticity check to claim today. Before adding automatic updates, define signed manifest/package formats, pin trusted publisher identity, validate hashes/signatures before execution/replacement, reject downgrade/tampering as appropriate, and test recovery/rollback.

Recommended release preparation:

1. Resolve project licensing and contributor/IP provenance with the owner and counsel.
2. Generate a per-release SBOM and third-party notices from resolved packages and actual publish output; inventory manually bundled files.
3. Keep private PDBs and any obfuscation maps outside public packages. Preserve symbols for crash diagnosis.
4. If distribution warrants it, Authenticode-sign final binaries/installers with an owner-controlled protected key and timestamp; verify signatures in release automation. No key or signature was created here.
5. Treat identifier-only obfuscation as optional friction. Evaluate WPF/XAML, reflection and serialization behavior in a disposable release build before adoption. Do not use DRM, anti-debugging or self-modifying defenses.
6. Reproduce builds from a reviewed source revision and record hashes/toolchain versions where practical.

## Files changed

- Framework/project configuration: `Arcadia.sln`; all nine `.csproj` files; removal of the redundant Registry package and warning suppressions.
- SQLite implementation/tests: `Source/Arcadia.Core/Services/GameDatabase.cs`, `Tests/Arcadia.Tests/LibraryInfrastructureTests.cs`, and `Tests/Arcadia.Tests/MultiplayerInfrastructureTests.cs`.
- Settings/ignore rules: `.gitignore`, `Source/Arcadia.UI/settings.json`.
- Current status/docs: `AGENTS.md`, `README.md`, `CHANGELOG.md`, `DEVELOPER_GUIDE.md`, `PROJECT_SUMMARY.md`, `QUICK_START.md`, `arcadia_design_document.md`, `research_summary.md`, `docs/FEATURE_INVENTORY.md`, `docs/COMPATIBILITY_MATRIX.md`, `docs/TESTING.md`, `docs/INTELLECTUAL_PROPERTY_AUDIT.md`, this report and `docs/REPOSITORY_ARTIFACT_INVENTORY.md`.
- No user library database, local root settings file, existing tracked binary, root `LICENSE`, renderer source, remote repository or release was modified.

## Verification summary and owner-assisted checks

| Check | Result | Evidence scope |
|---|---|---|
| Baseline .NET 8 build | Pass, 0 warnings/errors | Isolated baseline copy |
| Baseline tests | Pass, 23/23 | Isolated baseline copy |
| .NET 10 restore/build | Pass, 0 warnings/errors | Current source snapshot in isolated copy |
| .NET 10 tests | Pass, 23/23 | Current source snapshot; temporary synthetic/test databases |
| NuGet vulnerability scan | No findings | Full solution, transitive packages included |
| Release publish | Pass | Framework-dependent Windows x64 publish inspected |
| SQLite compatibility | Pass for exercised checks | Legacy tests and isolated copy of current owner DB; original hash unchanged |
| WPF/game/controller runtime | Not performed | Requires interactive owner-assisted run |

Owner-assisted follow-up on the Windows machine: launch the published app and verify the existing wheel, settings, Smart Wizard, LAN Play screen, controller input, cached media display, database loading, and a legally obtained test game's existing launch configuration. Confirm the .NET 10 Windows Desktop Runtime is available. Test Direct3D11 only as existing app behavior; no renderer changes were part of this phase.
