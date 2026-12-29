# Arcadia Frontend

Arcadia is a Windows game frontend built with .NET 10 LTS, WPF, SQLite and SharpDX/Direct3D11. It combines a configurable game wheel with game-library, PC-launcher, emulator and arcade-oriented workflows. Its owner-originated Smart Wizard and LAN Play concepts are long-term flagship features.

This repository is under active development. Statements in historical design documents may describe plans rather than shipped features. See the implementation inventory and compatibility matrix before relying on a feature.

## Current implementation

- Aurora redesign: new theme system, custom title-bar shell, grouped navigation rail and restyled tabs.
- WPF game wheel with vertical, horizontal, curved and angled modes.
- SQLite-backed library and launcher scanning/import infrastructure.
- Emulator configuration and ROM-folder import workflows.
- Background media queue with cancellation-aware downloads.
- Settings persistence with atomic saves and backup recovery.
- Smart Wizard diagnostics, confirmed path repair, repair history and rollback.
- Original LaunchBox XML and HyperSpin XML library importers with metadata and media mapping.
- Modular multiplayer provider/session contracts with mock tests; no real provider adapter or Arcadia network lobby is currently shipped.

The feature set is free by design: no premium tier, watermark, launch delay or system cap. See [Free feature parity](docs/FREE_FEATURES.md) and [Aurora redesign](docs/REDESIGN.md).

Feature status and verification: [Feature inventory](docs/FEATURE_INVENTORY.md), [compatibility matrix](docs/COMPATIBILITY_MATRIX.md), [testing guide](docs/TESTING.md), [free feature parity](docs/FREE_FEATURES.md).

## Build and test

Requirements: Windows 10/11 x64 and the .NET 10 SDK / Windows Desktop Runtime.

```powershell
dotnet restore Arcadia.sln
dotnet build Arcadia.sln --no-restore
dotnet test Tests/Arcadia.Tests/Arcadia.Tests.csproj --no-restore -p:Platform=x64
```

Build the per-user Windows installer and its SHA-256 file:

```powershell
./build-installer.ps1
```

The setup executable is written to `dist\ArcadiaSetup-<version>.exe`. Every push to `main` runs tests, builds the installer and publishes a GitHub release with the setup executable. See [Installer, releases and updates](docs/RELEASE_AND_UPDATES.md).

See [AGENTS.md](AGENTS.md) for development constraints.

## Project direction

- [Vision](docs/ARCADIA_VISION.md)
- [Roadmap](docs/ROADMAP.md)
- [Smart Wizard architecture](docs/SMART_WIZARD.md)
- [LAN Play architecture and research](docs/LAN_PLAY.md)
- [Intellectual property and dependency licensing audit](docs/INTELLECTUAL_PROPERTY_AUDIT.md)
- [Phase 3.6 security remediation and modernization](docs/PHASE36_SECURITY_AND_MODERNIZATION.md)
- [Tracked build artifact inventory](docs/REPOSITORY_ARTIFACT_INVENTORY.md)
- [Free feature parity](docs/FREE_FEATURES.md)
- [Aurora redesign](docs/REDESIGN.md)
- [Installer, releases and updates](docs/RELEASE_AND_UPDATES.md)

## Data and licensing

Arcadia must not distribute proprietary games, firmware or encryption keys. Users provide their own legally obtained games and required files. Review third-party provider licenses and installation requirements before integration.

The current working tree contains an untracked `LICENSE` file identifying GPL-3.0, while older repository documentation says MIT. No license terms were changed during this work; the project license needs owner review before synchronization or distribution.
