# iFate combat, detection and movement update — 2026-11-05

Reviewed the current source, installed API 15 plugin manifests, live activation/recovery/performance logs, the installed Rotation Solver 7.5.7.15 IPC provider, and vnavmesh 1.2.3.15 IPC provider. Dependency versions are recorded in installed-dependencies.json. No external plugin binaries were replaced.

## Changes

- Updated the default local Dalamud build target to installed API 15 build 15.0.3.9-27-ga74096043.
- NPC-started FATEs with no running timer are eligible for continuous farming when NPC interaction and dialogue automation are enabled; timed-out events remain excluded.
- Empty FATE tables now obey the one-second refresh interval rather than rescanning every render frame. Zone name lookup occurs once per scan. Instance changes immediately invalidate the observation/progress cache, preventing old-instance disappearance evidence and waiting timers from carrying over.
- Runtime automation pauses while loading, dead or without a ready local player; logout cleanup runs once rather than repeatedly. Routes remain available through normal loading transitions.
- Backend compatibility details refresh every three seconds instead of probing all backends on every displayed frame. Failed-activation compatibility logs are limited to every fifteen seconds; activation retries remain responsive.
- Rotation Solver resolves mode types only from loaded provider assemblies, supporting both merged and split releases. It no longer scans installed-plugin folders or loads a second provider assembly to probe availability. A short bounded refresh picks up provider reloads.
- Starting another route or teleport cancels old playback; changing routes releases the old combat session before discarding its state. Deliberate replanning does not preserve the path it was meant to replace.
- Combat movement stops only paths it has started and replans meaningful destination changes, rather than restarting because a status sentence changed. Destinations must be finite and are kept within FATE bounds.
- Boundary recovery retains a healthy moving return path. It replans after a destination change or five seconds without progress instead of restarting every 1.25 seconds.
- Tank roundup follows the requested threshold of five engaged FATE mobs, tracked by stable game-object IDs and cleared when dead/despawned. Below five, choose the nearest unengaged FATE target; at five stop further deliberate pulls and retain one living focus. When fewer targets are available, fight what is already present. Boss encounters retain their existing non-roundup classification.
- Stand-and-fight mode disables routine spacing/kiting and cluster-centroid wandering. Melee approach uses the enemy hitbox and range hysteresis. After reaching range, stand still unless an area hazard or a moving target requires movement. RSR runs in its controller-owned focused mode so its automatic target selection does not fight iFate's held target. Rotation AoE skills are not disabled.
- Single-target casts are no longer inferred to be area hazards merely because they have an effect range. Escape-point scoring checks all nearby detected hazards, prefers a short safe step over circling for ideal range, and rejects out-of-FATE candidates. A real detected hazard can interrupt routine casting movement suppression. Generic geometry inference does not replace encounter-specific BossMod mechanics.
- Added Gil made / Spent / Net and Reset gil to the main panel. The initial wallet is a baseline, not earnings. The counter persists through plugin reloads and resets on character change. It tracks observed wallet changes, including non-FATE income/expenses; it is not a reconstruction of historical rewards or an event-by-event gil ledger.
- Fixed the test-coupling check's false positive on the data label "Dalamud live chat" while retaining checks for actual namespace references.

## Validation

Release build: zero warnings/errors with warnings treated as errors. Core suite: 69 passed. Runtime/service suite: 141 passed. Runtime test-coupling guard: passed. Regression coverage includes empty-zone polling, instance invalidation, loading/death guards, owned-path replanning, boundary progress/stall recovery, the five-mob threshold, hitbox/range hysteresis, single-target hazard rejection, short safe dodge scoring, and gil baseline/spending/reset behavior.

Installed provider inspection confirmed RotationSolverReborn.ChangeOperatingMode and current StateCommandType values; vnavmesh Nav.IsReady, Nav.PathfindCancelable, Path.Stop and SimpleMove.PathfindAndMoveTo signatures match the integration. The game-data samples for action 9 (Fast Blade) and 7381 (Total Eclipse) confirmed single-target and area CastType values respectively: https://v2.xivapi.com/api/sheet/Action/9 and https://v2.xivapi.com/api/sheet/Action/7381.

The separate original FATE Helper is unchanged. Previous iFate binaries and source changes are backed up under work/ifate-audit/before. Live observations are recorded separately after deployment; automated tests do not prove every encounter's telegraphs or five-mob pull behavior in every terrain.

## Observed live after deployment

- Dalamud reloaded the registered iFate copy successfully. The current profile has StandAndFightAfterRoundup=true and RoundupMobTargetCount=5.
- Rotation Solver accepted the focused/Henched control mode. Tax Dodging was fought and completed; the client then started a route to Putting the Fun in Fungicide.
- Main-panel gil counter visibly updated to gained 184, spent 100, net +84, matching the observed FATE payout and travel expense.
- The current encounter exposed four engaged mobs before it completed. The exact five-mob stop transition has regression coverage but was not observed in that live encounter.
- AoE-only dodge has its own display toggle in stand-and-fight mode; the old spacing/kiting toggle may stay disabled. The current pull target is retained until it is engaged, instead of switching to a newly closer mob during the approach.
