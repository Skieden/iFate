# Changelog

## Unreleased

- Removed temporary `ThirdPartyStubs/DalamudStub` test stub and project reference.
  - Deleted stub source and project files; updated test project to stop referencing the stub.
  - Removed leftover build outputs (`bin/` and `obj/`) from the removed stub to avoid accidentally packaging test artifacts.
- Extracted sightings queue/flush/requeue behavior into `iFate.Core` via `SightingsQueueProcessor<TPayload>`.
  - Added deterministic failure-injection unit tests that validate requeue and persistence fallback without Dalamud coupling.
- Expanded runtime diagnostics snapshot for sightings telemetry with reliability counters:
  - Total enqueued
  - Publish failures
  - Requeues
  - Persist failures
- Added test reliability guardrails:
  - `TESTING.md` guidance for core vs runtime integration test boundaries.
  - `scripts/check-runtime-test-coupling.ps1` CI gate to prevent accidental runtime-coupled tests.
  - `xunit.analyzers` package enabled in test project.

Notes:
- Tests now run against the real Dalamud runtime provided by the development environment / CI. Ensure the CI provides the required Dalamud assemblies when running tests.
# Changelog

All notable changes to this project should be recorded in this file.

The release workflow uses the section matching the current `Version` in `iFate.csproj` as the GitHub release notes body, so keep each released version section current before pushing a `v<version>` tag.

## [0.2.6-beta] - 2026-05-14
- Bump version to 0.2.6-beta.
- Add a new plugin icon asset at `assets/ifate-icon.png`.
- Improve diagnostics with an external compatibility matrix (required/recommended/optional/conflict guidance).
- Harden telemetry reliability with queue/requeue core extraction and failure metrics surfaced in diagnostics.

## [0.2.4-beta] - 2026-04-15
- Bump version to 0.2.4-beta

## [0.2.3-beta] - 2026-04-15
- Bump version to 0.2.3-beta

## [0.2.1-beta] - 2026-04-07
- Added a dedicated NPC FATE action engine that can locate event NPCs or objects, walk into range, and interact automatically.
- Restored missing teleport quick actions in the main UI and field-intel pane.
- Hardened Rotation Solver Reborn handoff so live combat evidence can arm the backend even when static FATE classification is imperfect.
- Added explicit Rotation Solver defer logging for sync, dialog, NPC-interaction, and out-of-bounds wait states.

## [0.2.2-beta] - 2026-04-09
- Bump version to 0.2.2-beta

## [0.1.11] - 2026-04-06
- Added a self-installer that detects XIVLauncher or Dalamud configuration automatically, installs `iFate` as a dev plugin, and updates `dalamudConfig.json` safely.
- Added a Windows setup bootstrapper built with Inno Setup around the raw self-installer.
- Added GitHub Actions release automation that builds the plugin package, raw installer, and setup wrapper.
- Fixed installer path resolution so `--root` never reuses stale `iFate.dll` paths outside the selected XIVLauncher root.
- Fixed installer config updates so only one active `iFate` dev-plugin registration remains for the selected root.

## [0.1.10] - 2026-04-06
- Added explicit Lakeland FATE classification overrides for `Behind Anemone Lines`, `Draconian Measures`, `A Beast among Men`, and `Calm a Chameleon`.
- Confirmed that `Creeping Nightshade` remains correctly classified as generic combat.

## [0.1.9] - 2026-04-06
- Stabilized vnavmesh custom route playback instead of incorrectly falling back to `SimpleMove`.
- Fixed mount-up routing handoff so long-distance routes resume correctly after mounting.
- Added arrival finalization so routes land and dismount cleanly near the target FATE.
