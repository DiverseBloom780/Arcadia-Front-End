# Arcadia vision

Arcadia is a polished Windows gaming frontend for organizing and launching a user's own PC games, arcade titles and emulated systems. The project aims to combine a configurable game wheel, reliable library management and practical diagnostics in one responsive WPF application.

The technical foundation is .NET 10 LTS, WPF, SQLite and the existing Direct3D11/SharpDX renderer. Qt is out of scope. The Direct3D11 renderer is unfinished and intentionally isolated from current library and diagnostics work.

## Owner-originated flagship concepts

### Smart Wizard

Smart Wizard is intended to help users understand and safely resolve library, configuration, launch and network problems. Its design favors explainable checks, proposed changes, previews, explicit confirmation, backups and rollback. Diagnostic providers should be extensible; they must not imply that a title is playable based on metadata or process creation alone.

### LAN Play

LAN Play is a long-term hub for compatible PC games, emulators and physical consoles, using their supported native netplay, system-link, local-wireless and tunneling technologies. Arcadia should orchestrate user-installed providers and provide compatibility and readiness information. It should not invent interoperability or replace provider protocols with one universal transport.

## Product principles

- Preserve a user's organization, metadata, favorites, collections, play history, paths and settings.
- Make the common path fast: cached local library/media should appear before network lookups.
- Keep background work cancellable and observable.
- Provide meaningful failures and actionable next steps.
- Build verified compatibility over time; label uncertainty clearly.
- Users supply their own legally obtained game files and required files. Arcadia does not distribute proprietary content.

See [the roadmap](ROADMAP.md) for sequencing and [the feature inventory](FEATURE_INVENTORY.md) for current status.
