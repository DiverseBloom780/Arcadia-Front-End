# Arcadia LAN Play and Multiplayer Architecture Audit

**Audit date:** 2026-11-27  
**Scope:** Read-only review of the current Arcadia worktree and primary upstream documentation. This audit does not add or replace multiplayer code.

> Historical snapshot. Current implementation status is in [LAN_PLAY.md](LAN_PLAY.md); the codebase now has provider/session contracts, a read-only catalog/detection layer and a LAN Play tab, but still no transport or lobby adapter.

## Existing Arcadia functionality

The current codebase contains no LAN Play service, lobby model, multiplayer provider contract, tunnel integration, or multiplayer UI flow. The only multiplayer-specific model field found is `Game.PlayerCount` and its derived `IsMultiplayer` property. Existing Smart Wizard and emulator-management services are separate and do not coordinate multiplayer.

## Provider landscape

- **Switch LAN Play (`switch-lan-play`)** carries Switch LAN packets through a client/server room. Its current README describes a PC client beside the console on the same router, a server room, UDP transport (default port 11451), optional TCP monitoring and optional authentication. The documented packet types are keepalive, IPv4, ping and IPv4 fragment; the server can learn source-to-LAN-IP mappings and broadcast unknown destinations. The project is GPL-3.0. It is a protocol-specific relay/tunnel, not a general lobby or emulator API. Arcadia should first integrate an installed/externally supplied client via a provider adapter or link only after a separate GPL/compliance review; avoid copying GPL implementation code into Arcadia. [Upstream repository and protocol](https://github.com/spacemeowx2/switch-lan-play)
- **XLink Kai** is a community-operated, cross-platform tunneling service for supported LAN/System-Link/AdHoc titles. Its official wiki lists physical platforms and emulator setup guides, including Dolphin and Ryujinx. The official Ryujinx guide says its support is experimental and Windows-only; it documents Ryujinx LAN titles that can connect with unmodified Switch consoles, while local-wireless titles require a modified console with `ldn_mitm`. Setup currently includes NPCAP and an administrator-run loopback bridge. Arcadia must not silently install drivers, change adapters, elevate itself, or bypass the user's consent. XLink remains a third-party service with its own accounts, software, community rules and terms. [XLink platform and emulator overview](https://teamxlink.co.uk/wiki/Main_Page), [Ryujinx/XLink integration and compatibility notes](https://teamxlink.co.uk/wiki/Ryujinx_XLink_Kai_Setup)
- **Ryubing/Ryujinx LDN** provides emulator-native local-wireless networking. Its current guide distinguishes emulator-only internet LDN (`RyuLDN`) from same-network `ldn_mitm`, and calls out per-title behavior, settings, firewall permissions and game/version requirements. `ldn_mitm` does not make arbitrary physical-console interoperability possible; the console and game must meet that provider's specific requirements. Arcadia should consume supported emulator launch/configuration APIs or documented settings rather than implement Switch wireless emulation. [Ryubing LDN guide](https://docs.ryujinx.app/guides/ldn-guide/)
- **Dolphin NetPlay** is native emulator-level deterministic netplay for GameCube/Wii, with same-version and identical-game-revision expectations, direct-connect and traversal options, public session browsing, and NAT/firewall limitations. It solves a different problem from transparent console LAN tunneling; do not advertise physical-console compatibility without validating the specific Dolphin title/network mode. Dolphin is GPL-2.0-or-later. [Dolphin NetPlay guide](https://dolphin-emu.org/docs/guides/netplay-guide/), [Dolphin license](https://github.com/dolphin-emu/dolphin)

## Interoperability and blockers

A unified hub can present common concepts (provider, game compatibility record, lobby/session, participant and connection state), but providers cannot be flattened into one transport. Some providers tunnel LAN broadcasts; others implement local wireless; native netplay synchronizes emulator input/state. Physical-console interoperability only exists for games/modes and provider combinations that explicitly support it. Discovery, game revisions, DLC/content parity, emulator version, NAT, firewall, same-subnet requirements, adapter capture, privilege and per-title quirks all affect compatibility.

The present project has no network security boundary or lobby authorization system. Any future public/private lobby service needs authenticated identity, server-side permission checks, rate limits, moderation/reporting, input validation, secret handling, expiring invite codes, abuse controls and safe handling of third-party process paths. LAN relay features should bind only as needed, avoid logging passwords/invite secrets, and clearly show when a provider exposes a public endpoint or enables peer connections. Community-hosted servers require an explicit trust, privacy, operator and configuration model.

Arcadia should remain an organizer/orchestrator. It must not ship game images, firmware, console keys, authentication material, or copyrighted system files; users select their own legally obtained files. Keep emulator/provider software user-installed or use separately licensed distributions. Obtain legal review before redistributing, linking, modifying or branding GPL or other third-party software, and review XLink/relay terms before presenting the service as an Arcadia-operated feature.

## Recommended modular boundary

Define a provider contract only when implementing the first adapter. Keep capability-specific operations optional instead of pretending all providers support the same features. Suggested contracts:

- Provider descriptor: ID/version, platform/game scopes, capabilities, licensing/installation source and compatibility manifest.
- Diagnostics: installed/connected/permission status and actionable remediation.
- Session operations: list/join/leave/create only for providers that actually support those actions.
- Compatibility result: title/platform/revision, console/emulator versions, LAN vs local-wireless vs native-netplay mode, required files/settings, known limitations and source timestamp.
- Process integration: start/stop/status for the vendor client, with explicit user approval for elevated or adapter changes.

The Smart Wizard should read compatibility declarations and report missing prerequisites. It should not invent support based solely on `Game.PlayerCount` or a successful process-start request.

## Smallest physical-console proof of concept

Use a **Ryujinx LDN 3.0.2+ Windows build through XLink Kai** and one title on XLink Kai's published **Switch LAN** compatibility list that is independently confirmed to work on that exact emulator build and Switch revision. XLink Kai's guide distinguishes these LAN titles, which can interoperate with unmodified Switch systems, from local-wireless titles, which require CFW/`ldn_mitm`. Run an owned copy of the same legally obtained game on the Windows PC and one physical console on the same LAN; install/configure Kai and its required capture/loopback dependencies manually; join the same Kai arena; enter the game's LAN mode; verify mutual discovery, a completed session and clean disconnect. Do not start with a public relay or Arcadia-owned server. Validate with the project owner because it requires their own console, game, network and approved emulator/provider setup.

This proof exercises physical/emulated interoperability without writing a tunneling implementation. Arcadia's first milestone should only detect/validate the configuration and provide an opt-in launch/status adapter; it should not implement a custom packet tunnel.

## Suggested milestones

1. **Compatibility catalog and diagnostics:** define schema/source attribution, title revisions, provider mode and prerequisite checks. Add no traffic-changing behavior.
2. **User-installed provider detection:** detect Kai and emulator versions; show documented requirements; no silent installs, admin actions or network changes.
3. **Local proof of concept:** guided handoff and manual connectivity verification for one approved game/provider combination. Capture diagnostic logs with secrets redacted.
4. **Lobby abstraction:** add invite/private rooms only after provider semantics, identity and moderation are designed; provider-specific public rooms remain provider-controlled.
5. **Community-hosted relay evaluation:** threat model, operator terms, authentication, monitoring and licensing review; ship a separately configured deployment only after security review.
6. **Broader provider adapters:** add Switch LAN Play and native emulator netplay as distinct capabilities; publish tested compatibility matrix and license notices.

## Sources and caveats

This is an engineering and licensing inventory, not legal advice. Upstream support matrices and software availability change; re-check the linked provider docs before implementing or publishing a compatibility claim. No runtime network interoperability test was performed during this audit.
