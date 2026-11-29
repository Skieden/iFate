# iFate 1.0 - Unified workspace and session dashboard

A major interface update across the full workspace and farming view, using the Auto FATE-inspired design: charcoal surfaces, violet accents, rounded cards, icon navigation, a draggable header and persistent run controls.

## Workspace
Eleven pages: Overview, Live FATEs, Intel, Routes, Progress, Settings, Diagnostics, Console, History, Plugins and Release notes. The Overview has live status tiles, a focused-FATE card and quick route/progression actions. Live FATEs keeps the detailed tracker/mapping tools accessible. Wide windows have searchable labelled navigation; compact windows use icons with tooltips.

Settings has seven categories: General, Farming, Combat, Travel, Appearance, Automation and Advanced. Technical IPC controls have moved into Advanced instead of occupying the main screen. The header switches between Farming and Workspace in both directions. The earlier workspace remains available as a recovery option.

## Timers and run information
The farming page and workspace Overview now show elapsed active time, time-limit countdown, estimated finish for FATE-count goals after enough data, completed/target FATEs, FATEs per hour, observed gemstone gains, wallet/goal progress, level XP and an upcoming-FATE list. Pause freezes active time. Scheduled breaks hold the displayed active timer. Spending gemstones does not subtract from the gained total. Finished managed sessions retain their final timer. Continuous legacy farming gets a session counter when observed; its clock is not persisted across reloads. Gemstone gains measure observed wallet increases, not independently verified reward attribution.

## Configuration repair
Saved farming collections now replace seeded defaults during load. Duplicate break-city entries and completion patterns from earlier reloads are cleaned up. Configuration schema is 33. Existing farming goals, item selections, queue order, spending settings and history are preserved; redundant city entries are normalized.

## Commands
Open `/ifate workspace`. Navigation aliases: `/ifate overview`, `tracker`, `intel`, `routes`, `progress`, `diagnostics`, `console`, `history`, `plugins` and `release`. Existing farming start/pause/resume/stop commands remain available. Ctrl+Stop finishes the current FATE; ordinary Stop cancels immediately.

## Validation
Release build with warnings as errors: zero warnings/errors. Core tests: 124 passed. Service tests: 143 passed. Runtime test-coupling guard passed. Regression tests cover repeated settings reloads, explicitly empty versus missing city lists, and gemstone gains across spending/pause.

Live assembly 1.0.0.0 loaded through CLI. All eleven workspace pages and seven settings categories rendered successfully. Controls fit at normal size and 780x560. Style/colour scopes returned to zero. Installed package files verified against normal install, active reload path and developer folder. The temporary CLI helper restored its original payload and unloaded. No farming run was started for these checks. Runtime render checks are not screenshot-based visual approval or an end-to-end test of every gameplay action.

The Overview was left open. Installed version: 1.0.0.0 (project release tag 1.0.0-beta). Backups: work/ifate-before-major-workspace and work/ifate-before-100-install-20261115-225822. Source: C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate. No Auto FATE implementation or artwork was copied.
