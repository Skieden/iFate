# iFate 1.7.32: comparison findings implemented

27 November 2026. CLI-only implementation, build and validation. No live installation or inventory action was performed.

## Changes

- Removed the disconnected pull toggle/helper from the active settings. Tanks retain uncapped client-loaded selected-FATE targeting. Added an optional mid-FATE progress cutoff for expanding pulls; combat, retaliation and Forlorn priority continue.
- Fixed fresh-bonus deferral to apply only to untouched 0%-progress bonus FATEs. They remain selectable when no non-deferred candidate exists.
- Added optional duty-ready pause, party-territory mismatch/unknown pause, keep-party-zone and party-target preference. Duty-ready uses managed addon notifications, with snapshots on start/resume; party state is checked within the existing managed-run cadence. Guard pauses require explicit resume. High-priority combat targets still outrank party preference.
- Added independent named farming profiles, per-character assignments and optional idle login application. Profiles never start automation. They exclude transaction recovery, history, finish actions, commands and inventory-maintenance opt-ins. Applying a plan preserves those current values and restores the previous plan if saving fails.
- Added shopping-entry archive/restore in the existing shopping page, retaining stock targets and preventing duplicate active items. No Auto FATE settings are imported.
- Added optional between-FATE Thavnairian onion feeding, validating the owned companion's rank cap and the item/action contract. Success requires both a one-onion inventory reduction and the expected companion cap increase.
- Added optional fully spiritbonded equipped-item materia extraction with a 1–14 per-run attempt budget. The selected item, equipped slot, native agent selection, prompt/item name and enabled button must match. Success requires the same equipment identity, reduced spiritbond and exactly one new game-data-identified materia.
- Both maintenance options default off. Persistent recovery intent is written before UI/action dispatch. Stop, unload, zoning, job/character changes or unconfirmed outcomes retain the intent and block another run until manual inventory review. A replay of the native operation is never attempted after reload. Companion green use is suspended while maintenance owns inventory.
- New inventory paths require the inspected FFXIVClientStructs `7.57.0.9480` contract. Other versions fail closed. Maintenance uses managed inventory/addon notifications and the existing run state machine; no new polling timer, disk scanner or native detour was introduced.
- Retained standard BossMod/RSR policy and exclusion of BossModReborn. The reference's edition-specific Viper override was deliberately not transplanted. iFate continues using the supported provider's own job action decisions.

## Main-window locations

- Run plan: Saved farming profiles; Between-FATE inventory maintenance.
- Run plan → Collection, recovery and pulling: party/duty guards and pull-progress cutoff.
- Shopping list: Archive next to active orders; expandable archived entries with Restore/Delete.

An interrupted maintenance action shows its pending kind in Run plan. Inspect the actual inventory/companion/equipment outcome, acknowledge the review, then explicitly resume or start. The review clears the recovery hold; it does not claim success or refund a consumed in-memory attempt.

## Validation

- Release/x64 solution: **0 warnings, 0 errors**, with warnings treated as errors.
- **562 tests passed**, zero failed or skipped: 346 Core and 216 plugin/contract tests.
- Regression coverage includes untouched bonus and pull cutoff boundaries, unknown party territories, archive round-trip/duplicates, profile recovery-state isolation, malformed profiles, persisted inventory intents, companion cap eligibility and strict onion/materia receipts.
- Runtime test-coupling guard and normal plugin package smoke check passed.
- Roslyn parsed 379 owned source files/46,518 lines without syntax errors. The previous full audit is retained; the new/changed source is separately recorded in the update evidence.
- Self-contained Windows x64 installer published and `--verify-package` passed for the 1.7.32.0 embedded archive. It uses the normal installedPlugins installation path and preserves existing settings through the established installer.
- All previous changelog sections remain both in the release notes and embedded in the plugin.

## Limits and retained differences

These tests do not establish a successful live onion feed, extraction, party guard response, NPC hand-in, combat rotation or shop trip. No running game was driven for validation. The explicit native contract checks reduce the supported surface; they cannot prove that a native client layout is crash-free.

The 1.7.31 comparison remains as the historical baseline. The updated 139-row matrix is `iFate-1.7.32-vs-AutoFateGrind-settings.csv`. Twelve newly observed property gaps now have independent implementation paths; two Viper properties remain an intentional provider difference. Each row retains `LiveParityVerified=false`.

Other deliberate differences remain: flat iFate objective-type exclusions, standard BossMod/RSR instead of the reference's bundled/edition-specific preset, pausing for uncertain collection outcomes, partial/machine-generated localization and iFate's existing navigation architecture. Full behavioral parity, lower lag and native crash freedom are not claimed. The prior audit's analyzer and lifecycle/persistence maintenance debt remains documented.

Deliverables: `Install-iFate.exe`, `iFate-1.7.32-beta.zip`, full `release-notes.md`, this report, updated comparison matrix and `iFate-1.7.32-evidence.zip`.
