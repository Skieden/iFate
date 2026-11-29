# iFate 0.2.8 expanded farming merge

Installed alongside 0.2.7.0 under XIVLauncher/installedPlugins/iFate/0.2.8.0. Saved config is byte-for-byte unchanged, installed package files (including Windows runtime dependencies) match the package, and prior versions remain available. The current game was not reloaded and no managed run, purchase, repair, chat reply, alert command, shutdown or travel was triggered.

Reload iFate or restart the game to use the new version. Open `/ifate config` for the farming plan, `/ifate deps` for readiness, `/ifate stats` for history/export, and `/ifate changelog` or `/ifate about` for details. Existing Settings > Farming run and compact Farming run plan remain available.

Added beyond 0.2.7:
- Automatic drop-zone plans for six relic goals, per-weapon quantities, actual achievement-backed Shared FATE progress and Yo-kai minion/watch preparation and skip rules.
- Named gemstone catalogue, automatic vendor routing, spending budgets, quantity limits, gemstone reserves, learned/owned collectible checks and multi-vendor trips. Shopping-list target zero means repeat purchases while the spending policy allows them.
- Self-only, NPC-only and self-then-NPC repair, with Grand Company fallback.
- Additional duration/relative-level/type/rule/bonus-age filters, ordered priorities, skip reasons, repeated-death exclusions and bounded recovery.
- Collection-objective pickup and batched native hand-in, owned-dialog checks, receipt confirmation and reward wait; competing BossMod FateUtils collection strategies are temporarily disabled while iFate owns collection.
- HP-limited multi-enemy pulls, reach/size limits, reaction delays and selection variety.
- Scheduled city or saved-spot breaks with optional wandering, return travel, active-time exclusion and manual-stop cancellation.
- Opt-in local staff alerts, beeps, pause/commands/close-game actions; delayed party-invite decline and optional configured reply. All new social/staff side effects default off.
- Temporary BossMod movement variation and chocobo upkeep; native stance selection. Required BossMod modules must exist in the active preset. Temporary changes are released on pause/stop/logout/disposal.
- Ordered fallback consumables, gearset start/queue-end policy, waiting mounts and navmesh-checked higher flight routes with direct fallback.
- Inn finish action via the verified installed Lifestream `inn` command, optional close-game action, and configured finish commands.
- Scoped colour/light appearance, login display, empty-area dragging, focused FATE-name format, farming tools, history export and dependency readiness.
- Nine farming-control languages. Eight non-English catalogues contain 199 machine-generated entries each; English uses originals. Existing iFate workspace/diagnostics and some dynamic text remain English. These are not human-reviewed translations or exact upstream UI parity.

Implementation differences: iFate keeps its existing combat backends and user presets instead of transplanting the upstream bundled combat preset. It uses its own vnavmesh route fallback, so the upstream BossMod obstacle-map blacklist is not applicable. The feature audit records every one of the 125 installed Auto FATE settings, including these differences; it does not claim identical internals or fully proven live parity.

Validation: Release build with warnings as errors: zero warnings/errors. Core tests: 117 passed. Service tests: 141 passed. Runtime test-coupling guard passed. Translation catalogues contain all generated source keys. Live native interactions, travel, vendor purchases, UI rendering and gameplay outcomes have not been exercised in game; compilation and unit tests cannot establish those outcomes.

Configure the plan before `/ifate start`. `/ifate pause`, `resume`, `stop`, `stop soft`, and `run <count>` are available. Global stop cancels owned work and never re-arms a managed run. An interrupted managed run requires explicit restart.

Source project: C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate
Review patch: iFate-0.2.8-Expanded-Merge.patch (against the preserved 0.2.7 working-tree snapshot).
Source archive: iFate-0.2.8-Source.zip (project sources, resources and build scripts, excluding generated outputs and local config).
Package: iFate-0.2.8-Expanded-Merge.zip

Behavioural/API references:
- https://github.com/Sojiroh/FFXIV-FATEAutopilot (public fork of Auto FATE Grind; installed 2.24 configuration also inspected).
- https://github.com/aers/FFXIVClientStructs
- Installed BossMod Reborn and Lifestream IPC/action contracts.
No upstream implementation source or localisation resources were copied. Factual game IDs/locations and IPC names were cross-checked; the farming implementation and translation catalogues are new. The Auto FATE installation was not changed.
