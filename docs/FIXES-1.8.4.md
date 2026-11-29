# iFate 1.8.4-beta: audit repairs and companion progression

27 November 2026. CLI/filesystem implementation and verification. The 1.8.3 audit remains the historical evidence snapshot.

## Repairs

- F01: NPC approach tracking has a five-second no-movement deadline and a sixty-second overall approach deadline, even if the player is moving in circles. Reject failed approach coordinates, try a different nearby floor-valid position, confirm the native interaction range before opening dialogue, and pause after three failures. Foreign movement paths do not spend this budget. Combat/dialogue cleanup resets the approach context.
- F02: the existing combat decision path now observes confirmed action-sequence changes, target HP and FATE progress. Thirty seconds without progress sends the owned BossMod/RSR handoff through the existing retry/switch/pause budget. Spawn waits, paused runs, gathering, dialogue, sync/loading, casting, dodge commitments and invalid targets suspend the watchdog. Action activity counts during zero-damage phases; missing telemetry uses conservative guards. This is not a proof that every invulnerable mechanic can be classified.
- F03: native achievement requests use three-attempt budgets with ten-second one-shot deadlines. Reply acknowledgements, request replacement, character changes and disposal invalidate old callbacks. Retain saved progress/pace, show timeout freshness, and expose Retry native rank request. The native hook/delegate-root lifecycle remains intact; cancellation errors cannot prevent hook detachment.
- F04: rejected strategy batches are no longer cached as fully applied. A bounded backoff retries the unchanged desired key. Keep successful owned overrides if another track fails, then expose a degraded state after exhaustion. Private presets include a passive AutoTarget helper with Retarget Never, rather than enabling new autonomous pulls. Original user presets are preserved.
- F05: a nonzero foreign FATE ID is always rejected. Zero-ID fallback requires the game's explicit starter/objective identity instead of proximity alone.
- F06: native-gold-receipts.json stores pending rewards before consumption and records acknowledgement only after consumer success and an atomic journal save. Consumer/acknowledgement failures retain receipts, preserve timestamps and retry without duplicate session credit. Exhausted entries remain for reviewed retry from the main rank panel. Completion-history save failures restore the prior in-memory record. Unreadable journals are preserved and reported. Persistent disk failure cannot promise durable storage; delivery holds after bounded failures rather than spinning.
- F07: the background log writer prunes closed matching parts at file open/rotation using fourteen-day, eight-part and 128-MiB budgets, with headroom for the active part. Active and unrelated files are preserved. Locked-file failures are reported; they cannot force deletion or close the active stream. A final bounded log record can cross a part threshold.

## Chocobo UI and overlay

The main companion controls and compact overlay now show companion rank out of 20, current-rank XP and percentage, a slim XP bar, and current rank cap in the details. An onion-required cap is distinct from Rank 20 MAX; unavailable data is not fabricated as completed progress. Progress uses the existing companion update cache, checks current character/loading state, and does not summon/feed a companion for display. BuddyRank.ExpRequired rows 0–20 and companion action unlock link 18 were checked directly against the installed game data through CLI.

## Verification

- Release/x64 build with warnings as errors: zero warnings/errors.
- 640 offline tests passed: 420 Core and 220 plugin/contract; none failed/skipped. Fourteen new regression cases cover the repaired policies, file-backed journal failures/reload, sequence wrap, idempotent credit, retention and companion display states.
- Runtime test-coupling guard and normal plugin package smoke check pass.
- Every prior release-note section is retained, verified against the previous complete 1.8.3 notes after newline normalization.
- No new native detour or repeating timer was introduced. Existing managed state-read cadence remains; this update is not literally polling-free and no lag/DPS benchmark is claimed.
- Offline checks do not establish successful live NPC hand-in, every-job rotation, difficult-terrain navigation, all-mechanic dodge coverage or native crash freedom. Windows x64/XIVLauncher/Dalamud prerequisites and first-time live-install limitations remain as documented.
## Live deployment evidence

The normal-folder installer exited 0 and Dalamud loaded exactly one iFate 1.8.4.0 copy under installedPlugins. All three installed DLL hashes match the tested build. The bridge reported the existing managed run resumed; no separate manual start was issued.

Read-only live diagnostics show the new companion line: Rank 17/20, XP 279,392 / 3,174,000 (9%), current rank cap 18. The character line shows actual MCH level 83 while combat level sync is 78. Current-zone rank is 2/3 with 47/60 progress and 13 gold clears remaining. Standard BossMod reports an active rotation using the selected Questionable preset; RSR is off while BossMod owns combat.

This confirms load/ownership/data plumbing, not a complete live NPC hand-in, a new gold receipt/reload transaction, or a forced provider-failure recovery. Those failure paths were exercised by offline regression tests. CLI validation did not inspect rendered UI.