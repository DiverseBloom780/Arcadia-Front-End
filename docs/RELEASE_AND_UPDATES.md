# Installer, releases and updates

**Status:** implemented, compiled and automated-tested. On 2026-12-29 the built installer was exercised on temporary folders (silent install, overwrite with backup, installed app start in an isolated test profile, install with registry entry and shortcuts, full uninstall, setup window layout). Push `a4675e9` ran the release workflow successfully and published release `v1.1.0`. A token-authenticated live check then detected `v1.1.0` from 1.0.0, reported `UpToDate` at 1.1.0, and downloaded the setup with a matching SHA-256. Starting setup from inside the running app and updating the owner profile were not exercised; see [testing](TESTING.md).

## What the setup executable does

`dist/ArcadiaSetup-<version>.exe` is a per-user installer built by `build-installer.ps1`. It is an original WinForms bootstrapper that embeds the published single-file `Arcadia.exe`:

- Installs to `%LocalAppData%\Programs\Arcadia` by default (no administrator rights, `asInvoker` manifest). The folder can be changed in the setup window or with `--dir <full path>`.
- Creates a Start Menu shortcut and an optional desktop shortcut, and writes the per-user Apps & features entry at `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Arcadia`.
- Keeps a copy of the previous program executable at `<install folder>\backup\Arcadia.previous.exe` before replacing it, and writes `<install folder>\install.json` with the installed version.
- Never reads, moves or deletes the Arcadia data folder (`%AppData%\Arcadia`: library database, settings, artwork and video themes).
- Stops with a clear message when Arcadia is running from the target folder. The updater starts setup with `--wait-for <pid>` so the running app can exit first.

Setup options:

| Option | Effect |
|---|---|
| (none) | Show the setup window. |
| `--silent` | Install or update without a window. Exit code 0 on success. |
| `--dir <path>` | Install to a full path other than the default. |
| `--wait-for <pid>` | Wait up to 90 seconds for that process (the running Arcadia) to exit. |
| `--relaunch` | Start the installed `Arcadia.exe` after a silent install. |
| `--no-desktop-shortcut`, `--no-start-menu-shortcut`, `--no-registry` | Skip those integration steps (used by automated tests). |

Setup writes a simple log to `%TEMP%\ArcadiaSetup.log`.

### Uninstall

Every install registers `Arcadia.exe --uninstall` (and `--uninstall --silent`) as its uninstall command. Uninstall removes the HKCU uninstall entry, the Start Menu and desktop shortcuts and the program folder. It does not remove `%AppData%\Arcadia`. It refuses to act when the running executable is not the registered installed copy, so a development build cannot remove another folder.

## Build an installer locally

```powershell
./build-installer.ps1                  # uses Version from Directory.Build.props (1.1.0)
./build-installer.ps1 -Version 1.2.0   # explicit version
./build-installer.ps1 -SkipTests       # skip the dotnet test step
```

The script publishes `Source/Arcadia.UI` as a self-contained single-file win-x64 app (compressed, about 75 MB), creates `artifacts/installer/payload.zip`, builds `Tools/Arcadia.Installer` with that payload embedded, and writes:

- `dist/ArcadiaSetup-<version>.exe` (about 118 MB)
- `dist/ArcadiaSetup-<version>.exe.sha256` in `sha256sum` format

`dist/` and `artifacts/` are git-ignored and are not committed.

## Automatic releases from pushes

`.github/workflows/release.yml` runs on every push to `main` (and by manual `workflow_dispatch` with an optional version):

1. Computes the next release version: no tag → `Version` from `Directory.Build.props` (1.1.0); otherwise increments the patch of the newest `v*` tag (for example `v1.1.0` → `1.1.1`).
2. Runs the automated tests in Release.
3. Builds the installer with `build-installer.ps1 -Version <version>`.
4. Creates GitHub release `v<version>` with generated release notes and uploads `ArcadiaSetup-<version>.exe` and `ArcadiaSetup-<version>.exe.sha256`.

The workflow uses the repository `GITHUB_TOKEN` with `contents: write`. No binaries are added to the git history.

## In-app updates

- `GitHubUpdater` reads the latest release from `UpdateSettings.GitHubOwner` / `GitHubRepository` (defaults `DiverseBloom780` / `Arcadia-Front-End`). Old placeholder values (`yourusername` / `Arcadia`) are replaced with these defaults when settings load.
- The current version comes from the assembly version (`AppVersion.Current`, from `Directory.Build.props` or the workflow `-Version`), not from the editable settings file.
- An update is offered when the latest release tag is a newer semantic version. The updater looks for an `ArcadiaSetup*.exe` asset and the matching `<asset>.sha256` asset. It downloads through the GitHub API asset URLs (`api.github.com/.../releases/assets/<id>` with `Accept: application/octet-stream`, which redirect to a signed `release-assets.githubusercontent.com` download) when the release provides them, because this private repository returns 404 on `github.com/.../releases/download/...` page URLs with the owner token; otherwise it falls back to the asset's release page URL. Releases without both assets show notes only.
- The **Updater** tab shows the version, release notes, an install button and download progress. **DOWNLOAD & INSTALL UPDATE** downloads to `%TEMP%\ArcadiaUpdate`, verifies the SHA-256 checksum, starts setup with `--silent --wait-for <pid> --relaunch`, then Arcadia closes. Setup waits for the process, backs up the old executable, installs the new one and starts Arcadia again.
- The startup check (Settings → General → "Check for updates on startup") asks **Download and install it now?** when an update with an installer is available. **Yes** opens the Updater tab and starts the same verified download; **No** continues without changes. Arcadia never installs an update without this click.
- Downloads and the installer path use HTTPS, a trusted-host check and a required SHA-256 match. The installer is unsigned; Windows SmartScreen may show a warning for downloaded setup files.

### Private repository access

The `Arcadia-Front-End` repository is private. GitHub does not show releases or assets to anonymous clients, so the updater needs a token for this repository:

- Enter a GitHub token in **Settings → General → GitHub access token** (entered as a password box and stored in the local `settings.json`), or
- set the `ARCADIA_GITHUB_TOKEN` environment variable.

The token needs read access to the repository. The Git Credential Manager token stored on the owner's PC during the push has `repo`/`workflow` scopes and works for the owner. If the repository is made public, no token is needed. A missing token or a private repository returns: "The GitHub repository was not found or is private. Add a GitHub token in Settings or make the repository public."

`UpdateSettings.AutoDownloadUpdates` remains persisted only; downloads start after the update prompt or the Updater tab button is clicked.

## Not done / limits

- No code-signing certificate: SmartScreen or antivirus may warn about the unsigned setup file.
- Full installer per update (about 118 MB); no binary delta updates and no silent install without a click.
- Windows x64 only, per-user install only (no all-users install, MSI or MSIX package).
- The repository stays private until the owner changes it; a token is then needed on each PC.
- A complete in-app update from a published GitHub release (start setup, wait for Arcadia to exit, silent install, relaunch) was not exercised inside the running app. The setup engine, uninstall path and download/checksum steps are covered by tests and temporary-folder checks.
