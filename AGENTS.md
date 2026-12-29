# Arcadia development instructions

## Project guardrails

- Arcadia is a Windows .NET 10 LTS application using WPF, SQLite and SharpDX/Direct3D11. Never add Qt.
- Preserve existing UI styling, owner concepts, launch behavior and all user data. Prefer narrow changes over rewrites.
- Do not perform destructive migrations, delete user files, or overwrite existing configuration/media without a recovery path.
- Do not modify the unfinished Direct3D11 renderer unless a task explicitly asks for it.
- Treat the Smart Wizard and LAN Play as owner-originated flagship concepts. Extend their existing work.
- Do not claim integrations, compatibility or runtime behavior without evidence. Keep implemented, compiled, automated-tested, runtime-verified and proposed states distinct.
- Users provide their own legally obtained games, firmware and required system files. Arcadia must not package proprietary game data, firmware, keys or credentials.

## Data, networking and security

- Keep SQLite schemas backward compatible; migrations must be additive, transactional and tested against legacy databases.
- Use column-scoped updates when asynchronous or stale data could overwrite user edits. Use parameterized SQL and bounded SQLite busy waits.
- Keep network work asynchronous, cancellable and outside critical library loading. Do not log passwords, invite secrets, keys or complete sensitive configuration values.
- Never silently install third-party software/drivers, elevate Arcadia, change network adapters, open firewall ports or create public relay infrastructure.
- Verify third-party terms and licenses before redistributing or linking software. Do not change project license terms without owner approval.

## Workflow

- Read the existing implementation and docs before adding services or architecture.
- Add focused automated tests for new service behavior and mock external/network providers.
- Build and test after each major milestone. Do not use a real game collection for performance tests; use temporary synthetic databases.
- Do not push, force-push, reset, clean, delete, or overwrite repository contents without explicit approval.
- Leave unrelated untracked files untouched. This repository currently has tracked build outputs; do not bulk-clean them as part of normal development.
- Update `docs/FEATURE_INVENTORY.md`, compatibility claims, `CHANGELOG.md` and relevant architecture docs when status changes.

## Source of truth

Use `docs/` for current implementation status and engineering plans. Older concept documents remain useful as design history but are not proof that a feature exists. See `docs/TESTING.md` for verification procedures.
