# Arcadia intellectual property and dependency licensing audit

**Review date:** 2026-11-28  
**Purpose:** Owner review before any licensing, packaging, or publication decision. This is an engineering inventory, not legal advice or a formal legal opinion.

> **Phase 3.6 update:** This document preserves the dependency/license baseline captured before modernization. The solution now targets .NET 10 and uses Microsoft.Data.Sqlite 10.0.15 with SQLitePCLRaw. Current dependency findings, resolved advisory status, publish inventory and current license notices are in [the Phase 3.6 report](PHASE36_SECURITY_AND_MODERNIZATION.md). The project-license conflict remains unresolved; no terms were changed.

## Executive summary

- Arcadia's source remains under an unresolved licensing decision. This audit did not edit the root `LICENSE`, add a license declaration, publish code, stage files, commit, or push.
- The local, untracked root `LICENSE` contains GPL-3.0 text, while older documentation described MIT; the `LICENSE` file is not tracked in Git. It was left untouched. Resolve this conflict with the owner before staging or distributing any Arcadia code.
- No package in the current production NuGet graph was identified as GPL, AGPL, or LGPL. Most direct production dependencies use permissive MIT terms; the SQLite distribution is public domain with a limited Microsoft Public License (MS-PL) exception for specific EF6 SQL-generation files/assemblies.
- The historical significant license item was `System.Data.SQLite` 1.0.119, which pulled SQLite EF6/LINQ-related components. Phase 3.6 replaced that provider with `Microsoft.Data.Sqlite` plus SQLitePCLRaw. The current Phase 3.6 publish did not contain the old provider or EF6 assemblies. Preserve the new provider notices and verify exact release contents as documented in the Phase 3.6 report.
- The pre-modernization NuGet graph reported advisories for `System.Drawing.Common 4.7.0`, `System.Data.SqlClient 4.8.1`, `System.Net.Http 4.3.0` and `System.Text.RegularExpressions 4.3.0`. Phase 3.6 removed these packages from the resolved .NET 10 graph; the fresh scan is recorded in the Phase 3.6 report.
- `System.Data.SQLite` 1.0.119 was marked deprecated by its publisher. Phase 3.6 moved to `Microsoft.Data.Sqlite` 10.0.15; see the compatibility and test evidence in the Phase 3.6 report.
- SharpDX 4.2.0 is MIT-licensed but its upstream repository was archived in 2019. Arcadia still references it in Direct3D11/XInput files. This creates maintenance risk, not a source-disclosure obligation. The renderer remains untouched.
- Existing repository history documents the application evolving from game-wheel/UI and launcher work into the current project. The owner identifies Smart Wizard and LAN Play as original flagship concepts. Git history by itself does not prove authorship, assignment, or ownership; contributor agreements and a source provenance record are still needed for a defensible commercial chain of title.
- Recommended protection is ordinary release hygiene: preserve notices, maintain a dependency/SBOM inventory, keep secrets out of builds, and Authenticode-sign release binaries. Obfuscation is optional friction, not a security boundary. No obfuscator or invasive runtime defenses were added.

## Scope and method

Inspected all current `.csproj` files, the solution, source references to packages, tracked binary filenames, repository documentation and visible Git history. `dotnet list Arcadia.sln package --include-transitive --no-restore` supplied the resolved package graph from local restore assets. Package versions are explicitly pinned in project files. There are no `Directory.Packages.props` or `packages.lock.json` files, and no third-party notices/SBOM are maintained.

The pre-Phase 3.6 project graph covered production application projects and `Tests/Arcadia.Tests`; its old dependency notes below are historical. The current .NET 10 resolved graph and inspected publish are documented in the Phase 3.6 report. Test-only packages should not be shipped in an application installer. Git tracks 170 compiled `.dll`/`.exe`/`.pdb` files under generated `bin`/`obj` paths. The complete list and release-preparation proposal are in [the artifact inventory](REPOSITORY_ARTIFACT_INVENTORY.md). These historical binaries are not authoritative for the current publish. No generated artifact was deleted or untracked.

Inspect the final publish directory and package contents before issuing a third-party notice file. NuGet metadata and upstream license files are the evidence sources; a full source-level audit of every transitive package and every bundled Windows runtime component remains future release work.

Those EF6/SqlClient/old SQLite packages describe the pre-Phase 3.6 graph only. The current provider graph is `Microsoft.Data.Sqlite` (MIT) with SQLitePCLRaw (Apache-2.0) and public-domain SQLite native code. Use the exact resolved package graph and actual publish output as release inputs; per-package notices and manually included assets still require verification.

## Dependency inventory

| Project / package | Version | License or terms found | Distribution and source-disclosure impact |
|---|---:|---|---|
| `Newtonsoft.Json` (Core, Emulators, Launchers, Media, SmartWizard, UI, Updater) | 13.0.4 | MIT | Proprietary distribution is compatible. Include copyright and license notice when redistributing package binaries. |
| `System.Data.SQLite` (historical Core dependency) | 1.0.119 | Public domain for main provider/SQLite code; specific EF6 SQL-generation files are MS-PL | Removed in Phase 3.6. Historical outputs may remain tracked; current publish inspection found no old SQLite/EF6 assemblies. Keep this row as provenance, not a current dependency. |
| `Microsoft.Win32.Registry` (historical explicit Launchers reference) | 5.0.0 | MIT | Explicit reference removed in Phase 3.6 as redundant with SDK assets. Verify resolved output rather than assuming this old package is present. |
| `SharpDX`, `SharpDX.Direct3D11`, `SharpDX.DXGI`, `SharpDX.Mathematics`, `SharpDX.XInput` (UI) | 4.2.0 | MIT | Permissive with notice retention; no source-disclosure obligation. Upstream is archived/unmaintained, so plan a compatibility-tested replacement evaluation separately. |
| `Octokit` (Updater) | 9.0.0 | MIT | Permissive with notice retention; no source-disclosure obligation. Also review GitHub API terms/branding separately from the library license. |
| `Microsoft.NET.Test.Sdk` (tests) | 17.8.0 | MIT | Development/test dependency; exclude from runtime release unless actually bundled. |
| `xunit`, `xunit.runner.visualstudio` (tests) | 2.5.3 | Apache-2.0 | Development/test dependencies; retain license/notice if redistributed. Apache-2.0 includes NOTICE and patent provisions where applicable; no Arcadia-source disclosure requirement. NuGet currently labels xUnit 2.5.3 legacy/deprecated and directs users toward v3. |
| `coverlet.collector` (tests) | 6.0.0 | MIT | Development/test dependency; exclude from runtime release unless actually bundled. |
| .NET / WPF / Windows Forms framework references (pre-modernization baseline) | .NET 8 Windows Desktop shared framework | Microsoft .NET/runtime licensing and Windows terms | The project has since moved to .NET 10. The current publish remains framework-dependent; see Phase 3.6 report. |

### SQLite package detail

Before Phase 3.6, Arcadia used `System.Data.SQLite` through `SQLiteConnection`, commands and readers. No Arcadia Entity Framework APIs were found, although the old package graph and tracked outputs included EF6-related assemblies. Phase 3.6 replaced the provider with `Microsoft.Data.Sqlite`; the current publish inspection confirms the old provider assemblies are absent. The provider migration preserved schema and SQLite file format and was checked against legacy-schema tests and an isolated copy of the owner database. See the Phase 3.6 report for evidence and limitations.

### Dependencies that could require disclosure or special handling

1. **MS-PL exception inside System.Data.SQLite EF6 components:** MS-PL requires source-form distributions of covered software portions to use MS-PL and include its license; it also requires retaining notices for distributed portions. Its compiled-code conditions do not, by themselves, require publishing unrelated Arcadia source. Verify the exact package assembly/file scope and license text before shipping.
2. **Apache-2.0 test tooling:** preserve license/NOTICE and patent/attribution requirements if any tooling binaries are redistributed; keep test-only tools out of the product package.
3. **Future emulator/network components:** the LAN Play research already documents potential GPL-licensed providers such as Switch LAN Play and Dolphin. Do not link, embed, modify, redistribute, or bundle a future provider without a component-specific license and integration-model review. User-installed independent applications may present a different analysis than linked or bundled code; obtain counsel for the chosen model.
4. **Platform APIs and marks:** Steam, GOG, Epic, GitHub and emulator/provider integrations have separate API terms, branding rules, or service terms beyond NuGet package licensing. Review them before presenting an integration as endorsed or before using logos/marks in a release.

### Permissively licensed alternatives

- **SQLite:** Current provider is `Microsoft.Data.Sqlite` under MIT with SQLitePCLRaw under Apache-2.0 and public-domain SQLite native code. Preserve applicable third-party notices.
- **DirectX bindings:** Vortice.Windows is MIT-licensed and includes Direct3D 11 bindings. It is a possible future evaluation; no renderer replacement was part of Phase 3.6.
- **JSON and GitHub API clients:** Newtonsoft.Json and Octokit are MIT-licensed. The explicit Microsoft.Win32.Registry reference was removed in Phase 3.6 as redundant. No license-driven replacement is needed.

No AGPL or LGPL dependency appeared in the resolved project graph from the current restore assets. This finding is limited to those project/package inputs and is not a blanket claim about assets copied manually, generated binaries, future dependencies, or data/media files.

### Separate security and maintenance findings

The pre-modernization graph was checked with `dotnet list Arcadia.sln package --vulnerable --include-transitive --no-restore` on 2026-11-28. NuGet reported:

- `System.Drawing.Common 4.7.0` — **Critical** advisory `GHSA-rxg9-xrhp-64gj`.
- `System.Data.SqlClient 4.8.1` — **High** `GHSA-98g6-xh36-x2p7` and **Moderate** `GHSA-8g2p-5pqh-5jmc`.
- In UI/tests, `System.Net.Http 4.3.0` — **High** `GHSA-7jgj-8wvc-jh57`; `System.Text.RegularExpressions 4.3.0` — **High** `GHSA-cmhx-cq75-c4mj`.

These were transitive package-graph alerts, not proof each vulnerable code path was reachable or each package DLL landed in the final deployment. Phase 3.6 removed the packages from the current graph and publish; a fresh scan reported no vulnerable packages. The flagged package families are permissively licensed; these alerts did not create source-disclosure duties.

The pre-modernization .NET 8 target reached end of support on 2026-11-10. Phase 3.6 retargeted the solution to .NET 10 LTS without replacing WPF; framework and WPF runtime limits are documented in the Phase 3.6 report.

## Arcadia-original code boundary and history

The owner identifies the following as Arcadia-originated product work, subject to contributor-rights verification: the Smart Wizard concept and diagnostic/repair workflows; LAN Play as a unified multiplayer hub/provider orchestration concept; the game-wheel/front-end experience; library scanning and ROM-folder import orchestration; emulator configuration and direct launch configuration; user-data-safe diagnostics, repair preview/history/rollback; and Arcadia's provider/session contracts. In the current worktree, Smart Wizard, LAN Play service contracts and much of the reliability infrastructure are project code, while LAN Play's actual network adapters, lobbies and relay service are not implemented.

Third-party boundaries currently include .NET/WPF/Windows Forms, SQLite/System.Data.SQLite, Newtonsoft.Json, Octokit, SharpDX and test packages. Steam/GOG/Epic/TeknoParrot/emulator programs and user game/firmware files are external products or user-provided content; the integration code must not be described as ownership of those products or their trademarks. Arcadia must continue to require users to supply legally obtained game files and system files and must not package proprietary content, firmware, keys or credentials.

Visible repository history begins with game-wheel/UI work dated 2026-01-07, includes launcher/emulator integration work around that period, an overhaul dated 2026-08-31, and media-download changes dated 2026-09-01. That establishes a limited project timeline, not individual authorship. The Phase 1/2/3 changes currently present in the worktree are uncommitted; their current diffs and local author context are not preserved in remote Git history. No formal contributor license agreement, IP assignment, copyright-holder inventory, signed release, or complete provenance/asset register was found in the reviewed project files.

Recommended provenance steps before commercial distribution:

- Keep a private, access-controlled source mirror and protect its backups; do not publish or push until the owner makes the licensing decision.
- Record author, date, source commit, concept/design origin, and any third-party input for each substantial original subsystem. Preserve the local changes and history while public publication is paused.
- For future contributors, use a counsel-reviewed contributor agreement or IP assignment that matches the owner's intended ownership model. Confirm rights for work already contributed rather than assuming Git author metadata transfers copyright.
- Maintain an asset register for icons, fonts, artwork, sounds, screenshots, trademarks and generated materials, with creator, source, license/permission and redistribution scope.
- Keep third-party source/binaries in clearly separated directories or package references and do not copy their code into Arcadia-owned namespaces without recording origin and license.

## Compatible source-protection and release options

### Authenticode code signing — recommended for public releases

Use the Windows SDK `SignTool` with an owner-controlled code-signing certificate, SHA-256 file digest and RFC 3161 timestamp. Sign every distributed executable artifact (application EXE, Arcadia DLLs, installer, updater/helper executables) after the final build/obfuscation step, then verify signatures in release automation. Protect signing keys using a hardware-backed key store or managed signing service; never commit `.pfx`, private keys, recovery codes or signing passwords. Keep unsigned test builds separate from signed release artifacts.

Authenticode tells a recipient which publisher signed a file and detects post-signing changes; it does not conceal source or make an unsafe application safe. Strong-name signing is generally unnecessary for a .NET application and Microsoft explicitly warns not to rely on strong names for security. Do not confuse the two. The current updater only presents a GitHub asset URL and does not install files or verify signatures. If it later installs files, it should verify the trusted publisher/hash before execution or replacement.

### .NET obfuscation — optional and test-gated

- **Obfuscar:** MIT-licensed .NET assembly obfuscator, appropriate for a low-cost local evaluation. The current NuGet feed contains a 3.0 beta line; pin an exact reviewed version, run only on trusted build outputs, and test WPF XAML/BAML, reflection, JSON serialization, plugin/provider discovery, and stack-trace diagnostics. It is not a supported security boundary and must not be allowed to rename public serialization/configuration contracts without explicit preservation rules.
- **Dotfuscator Community:** Visual Studio-distributed, free Community edition offers basic renaming; vendor comparison says WPF XAML renaming and commercial-use rights differ by edition. Review the current license before use in commercial builds. Professional is a commercial option that advertises WPF/XAML handling and modern .NET support; validate release terms, data handling, build integration, and runtime compatibility before purchase.
- **Eazfuscator.NET:** vendor documentation lists modern .NET and intelligent WPF/XAML symbol renaming. It is a commercial product; review its current terms, pricing, offline processing, build integration, deterministic/repeatable configuration, symbol handling and support policy during a short compatibility trial. Do not evaluate marketing claims as proof that protected Arcadia code cannot be recovered.

Use only identifier renaming initially. Avoid anti-debugging, debugger detection, runtime self-modification, encrypted configuration, or invasive tamper responses. Obfuscation can break WPF resource lookup, reflection, diagnostics and upgrades. Keep private symbol/map files and validate all screens, launch paths, settings migrations and diagnostics against the protected artifact. Never store a proprietary algorithm's only copy in a third-party cloud tool.

### Release hardening that does not depend on obfuscation

- Generate a release SBOM and a third-party notice bundle from resolved production dependencies; separately inventory manually bundled files and framework/runtime components.
- Generate and retain hashes for release artifacts; verify downloaded updater payload signatures before use.
- Keep debug symbols and source maps private; avoid embedding credentials or private endpoints in the client.
- Build from a reviewed commit in a controlled pipeline; ensure signing keys are only available to the release-signing job and are not exposed to general pull requests.
- Make the updater fail closed on invalid signatures, mismatched hashes or unexpected publishers; do not treat TLS alone as payload authenticity.

## Recommended next steps

1. Owner and counsel decide the intended Arcadia license/proprietary policy. Keep the current `LICENSE` untouched until then; reconcile the local file with the public repository state before any release or synchronization.
2. Create a generated dependency inventory/SBOM and third-party notices, including an output-directory audit to resolve whether EF6/MS-PL assemblies ship. Do not alter the license file during this step.
3. Review the 1.0.119 SQLite deprecation and flagged transitive vulnerability graph separately. Prototype a supported provider/package update against copies of legacy databases and test backups/rollback before deciding.
4. Preserve source provenance and obtain contributor rights for prior and future contributions; inventory UI and media assets.
5. When owner-authorized, run a protected-build pilot on a copy of the app using basic renaming only, then repeat automated tests and owner WPF runtime checks.
6. Before a public release, implement Authenticode signing and release verification. Keep the source publication decision separate from the binary distribution decision.

## Primary references

- NuGet: [System.Data.SQLite 1.0.119](https://www.nuget.org/packages/System.Data.SQLite/1.0.119), [System.Data.SQLite.Core 1.0.119](https://www.nuget.org/packages/System.Data.SQLite.Core/1.0.119), [System.Data.SQLite.EF6 1.0.119](https://www.nuget.org/packages/System.Data.SQLite.EF6/1.0.119).
- Upstream: [System.Data.SQLite copyright/licensing](https://system.data.sqlite.org/home/doc/trunk/www/copyright.wiki), [SQLite features and public-domain statement](https://system.data.sqlite.org/home/doc/trunk/www/features.wiki).
- Package license evidence: [Newtonsoft.Json 13.0.4](https://www.nuget.org/packages/Newtonsoft.Json/13.0.4), [Octokit](https://www.nuget.org/packages/Octokit/9.0.0), [Microsoft.Win32.Registry 5.0.0](https://www.nuget.org/packages/Microsoft.Win32.Registry/5.0.0), [SharpDX license](https://github.com/sharpdx/SharpDX/blob/master/LICENSE), [xUnit 2.5.3](https://www.nuget.org/packages/xunit/2.5.3), [xUnit runner 2.5.3](https://www.nuget.org/packages/xunit.runner.visualstudio/2.5.3), [coverlet.collector 6.0.0](https://www.nuget.org/packages/coverlet.collector/6.0.0).
- Transitive package evidence: [EntityFramework 6.4.4](https://www.nuget.org/packages/EntityFramework/6.4.4), [System.Data.SqlClient 4.8.1](https://www.nuget.org/packages/System.Data.SqlClient/4.8.1), and NuGet advisories for [System.Drawing.Common 4.7.0](https://www.nuget.org/packages/System.Drawing.Common/4.7.0).
- Alternatives: [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) is MIT-licensed Direct3D bindings and currently targets newer .NET versions; it is an evaluation lead, not a drop-in replacement. SharpDX is archived, and the renderer remains out of scope.
- SQLite alternative terms: [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite/), [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) (Apache-2.0), and [Microsoft .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core).
- Protection: Microsoft Learn on [SignTool and Authenticode](https://learn.microsoft.com/en-us/windows/win32/seccrypto/using-signtool-to-sign-a-file), [strong-name limitations](https://learn.microsoft.com/en-us/dotnet/standard/assembly/strong-named); [Obfuscar](https://github.com/obfuscar/obfuscar); PreEmptive's [Dotfuscator edition comparison](https://www.preemptive.com/products/dotfuscator/compare-dotfuscator-editions/) and [supported frameworks](https://support.preemptive.com/hc/en-us/articles/48641068598033-Supported-Frameworks-and-Development-Tools); Gapotchenko's [Eazfuscator .NET/WPF support](https://static.gapotchenko.com/eazfuscator.net/features/platforms-and-technologies).
- License text references: [System.Data.SQLite's stated MS-PL exception](https://system.data.sqlite.org/home/doc/trunk/www/copyright.wiki) and [SPDX's MS-PL text](https://spdx.org/licenses/preview/MS-PL.html).
- Arcadia boundaries: [feature inventory](FEATURE_INVENTORY.md), [LAN Play research](LAN_PLAY.md), [GitHub/source audit](GITHUB_AUDIT.md).
