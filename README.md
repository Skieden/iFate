# iFate

A modern Dalamud starter plugin scaffold for Final Fantasy XIV focused on FATE workflows.

## Recent Highlights
- self-installer for Dalamud dev-plugin deployment
- Windows setup bootstrapper built on top of the self-installer
- GitHub Actions release pipeline for packaged artifacts
- Lakeland FATE classification fixes for special-case chains and boss FATEs
- See `CHANGELOG.md` for release-by-release notes

## Included
- current API 14 SDK setup
- .NET 10 project alignment
- `/ifate` command
- persisted plugin configuration
- ImGui control window
- clean dispose cycle

## Direction
`iFate` is positioned as a cleaner FATE companion with room for:
- active zone tracking
- chain or boss FATE visibility
- routing and map support
- participation reminders
- compact open-world utility UI

## Local dev notes
1. Open this project in Visual Studio 2026 or Rider 2025.3.
2. Restore NuGet packages.
3. Build the project.
4. Add the build output folder to Dalamud dev plugin locations.
5. Release plugin builds now emit to `artifacts/plugin/Release`, including the generated `latest.zip` package under `artifacts/plugin/Release/iFate`.
6. When XIVLauncher is installed under `%APPDATA%/XIVLauncher`, plugin builds also copy `iFate.dll`, `iFate.deps.json`, and `iFate.json` into `%APPDATA%/XIVLauncher/addon/Hooks/dev/iFate` so the live dev plugin refreshes with the build output.
7. Use `/ifate` in game to open the control window.

## Live Presence Telemetry
1. iFate now includes an opt-in presence heartbeat so you can see active plugin users and their current locations on a shared collector.
2. In the plugin Controls tab, enable `Publish anonymous live presence to a collector`, then set the collector URL.
3. Each client uses a persisted anonymous install ID. By default the heartbeat includes world, zone, instance, map coordinates, active automation status, and current FATE context. Exact world coordinates stay off unless you explicitly enable them.
4. If you set a collector shared secret, the plugin sends it in the `X-iFate-Shared-Secret` header for write requests.
5. Telemetry is disabled by default. If you do not enable it, nothing is published.

## Presence Collector
1. The solution now includes `TelemetryCollector`, a small ASP.NET Core dashboard and API for live presence aggregation.
2. Run it with `dotnet run --project TelemetryCollector/TelemetryCollector.csproj`.
3. The default local collector URL is `http://127.0.0.1:5127`; configure that same base URL in the plugin Controls tab.
4. Collector settings live in `TelemetryCollector/appsettings.json`:
	- `PresenceCollector:DataDirectory` controls where snapshots and JSONL event logs are stored.
	- `PresenceCollector:SharedSecret` protects write endpoints if you want basic shared-secret gating.
	- `PresenceCollector:ActiveThresholdSeconds` controls how long a client remains active without a heartbeat.
5. Open the dashboard at the collector root URL to see active count, current zones, worlds, and per-client status.
6. The collector keeps a latest-state snapshot in `presence-snapshot.json` and appends write events to `presence-events.jsonl` under the configured data directory.
7. The read dashboard endpoints are intentionally simple. If you expose the collector outside a trusted network, put it behind your own authentication or reverse proxy instead of relying only on the shared secret.

## Self-installer
1. Publish the installer with `dotnet publish Installer/iFate.Installer.csproj -c Release -r win-x64`.
2. Distribute `Installer/bin/Release/net10.0-windows/win-x64/publish/iFate.Installer.exe`.
3. The installer embeds the SDK-generated `latest.zip`, detects the user's XIVLauncher/Dalamud root from `dalamudConfig.json`, extracts `iFate.dll`, `iFate.deps.json`, and `iFate.json` into `addon/Hooks/dev/iFate`, and registers that DLL in Dalamud dev-plugin settings.
4. If detection fails, the installer accepts `--root <path>` where the path contains `dalamudConfig.json`.

## Windows Setup Wrapper
1. Install Inno Setup 6 so `ISCC.exe` is available, or pass the compiler path explicitly.
2. Build the outer setup with `powershell -ExecutionPolicy Bypass -File Installer/build-setup.ps1`.
3. If `ISCC.exe` is not on `PATH`, use `powershell -ExecutionPolicy Bypass -File Installer/build-setup.ps1 -CompilerPath "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"`.
4. Distribute `Installer/dist/iFate-Setup-<version>.exe` when you want a standard Windows setup executable instead of the raw self-installer.
5. The setup bootstrapper embeds `iFate.Installer.exe`, launches it during install, and relies on the same Dalamud auto-detection and config-update logic as the raw installer.

## GitHub Actions Release Flow
1. The repo now includes `.github/workflows/release.yml`.
2. It runs on manual dispatch and on tags named `v*`.
3. The workflow restores the solution, extracts the matching section from `CHANGELOG.md`, installs Inno Setup 6 on `windows-latest`, builds the raw self-installer, builds the outer setup wrapper, and stages release assets.
4. Every run uploads workflow artifacts containing:
	- `iFate-<version>-latest.zip`
	- `iFate.Installer-<version>-win-x64.exe`
	- `iFate-Setup-<version>.exe`
5. If GitHub secrets `WINDOWS_CODESIGN_PFX_BASE64` and `WINDOWS_CODESIGN_PASSWORD` are configured, the workflow signs the raw installer before packaging and signs the outer setup EXE afterward. You can override the timestamp server with the repository variable `WINDOWS_CODESIGN_TIMESTAMP_URL`.
6. Tag runs publish those files directly to the GitHub release for the matching `v<version>` tag and use the matching `CHANGELOG.md` section as the release body.
7. The workflow fails fast if the pushed tag does not match the `Version` in `iFate.csproj`, or if `CHANGELOG.md` does not contain a matching version section.

## CI (Zero-Warnings)

- The repository includes a CI workflow at `.github/workflows/ci.yml` which runs on push and pull requests to `main`/`master`.
- CI builds and runs tests on `ubuntu-latest` and `windows-latest` and sets `TreatWarningsAsErrors=true`, so any compiler or analyzer warning will fail the run.
- To reproduce locally, run:

```bash
dotnet build iFate.sln -c Release -p:TreatWarningsAsErrors=true
dotnet test Tests -c Release -p:TreatWarningsAsErrors=true --no-build
```

- If you need a temporary bypass (not recommended), omit the `-p:TreatWarningsAsErrors=true` property, fix the underlying warnings, and re-run the checks before merging.

## GitHub Release Setup Helpers
1. To set the signing secrets and timestamp variable through GitHub CLI, run `powershell -ExecutionPolicy Bypass -File scripts/set-github-release-signing.ps1 -Repository <owner/repo> -CertificatePath <path-to-pfx> -CertificatePassword <password>`.
2. That script sets `WINDOWS_CODESIGN_PFX_BASE64`, `WINDOWS_CODESIGN_PASSWORD`, and `WINDOWS_CODESIGN_TIMESTAMP_URL` for the repository used by the release workflow.
3. It requires `gh.exe` and an authenticated GitHub CLI session.
4. To create the release tag that triggers the workflow, run `powershell -ExecutionPolicy Bypass -File scripts/create-release-tag.ps1`.
5. To create and push the tag in one step, run `powershell -ExecutionPolicy Bypass -File scripts/create-release-tag.ps1 -Push`.
6. The tag script reads `Version` from `iFate.csproj`, requires a matching `CHANGELOG.md` section, creates `v<version>`, and optionally pushes it to `origin`.

### Installer CLI
- `--dry-run` prints the detected install target and config changes without writing anything.
- `--no-ui` writes status to stdout or stderr instead of using message boxes.
- `--root <path>` overrides automatic XIVLauncher root detection.

## Important
The internal name is now `iFate`. In Dalamud, treat that internal name as permanent once you ship.
