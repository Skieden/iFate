## [1.9.0-beta] - 2026-11-29
- Keep fighting when mobs pull you over the FATE edge. Level sync is now treated as a level state (effective level within the FATE maximum, or the client's synced FATE) instead of requiring the player to stand inside the ring, so combat is no longer stopped and re-armed every time the character steps outside. While engaged with FATE enemies outside the ring the fight continues in place; boundary recovery only walks back once out of combat. A pending sync request no longer pauses an active combat session.
- One movement owner while BossMod fights. iFate no longer runs its own vnavmesh combat pathing alongside BossMod's NormalMovement. BossMod handles range, positionals and area avoidance; iFate keeps choosing the FATE target and only takes movement for its randomized sidestep, with BossMod's movement parked through a transient strategy and released afterwards. When no preset or the Questionable preset is configured, iFate installs and uses its own "iFate FATE combat" preset; the CLI bossmod action now selects it too.
- Automation candidates are every live FATE in the zone. The bonus/boss/farm-priority list filters now only change what the FATE list shows; previously they also limited what continuous farming, farming runs and zone switching would consider, causing idle waits and premature zone changes.
- Wait for chained follow-up FATEs using game data: when the finished FATE has a follow-up (a later FATE at the same location), wait up to 15 seconds and prefer the follow-up as soon as it appears. Other FATEs keep the short 2-second grace.
- Use standard BossMod's public IPC for preset, autorotation and preset-list queries; the reflection-based /vbm reader is only a fallback. IPC subscribers are cached and the BossMod/Reborn provider check runs at most every two seconds instead of several times per frame. Module-name queries only run when the public rotation-state channel is missing.
- Add a run-level forward-progress watchdog: if automation is armed but position, zone, FATE progress, target health and completions all stay unchanged for five minutes (excluding idle waits, breaks, dialogue, casting and teleports), the run stops combat and movement, skips that FATE for five minutes and continues. Three recoveries within thirty minutes pause the run for review.
- "Vary FATE selection" now only varies between FATEs that rank alike (within 20% + 30y of the best distance, 20 progress points and the same bonus state) instead of any of the top three.
- During a running FATE, world interaction only targets that FATE's native starter/objective NPCs; nearby unrelated event NPCs and objects are no longer interacted with. Prompts from a verified FATE NPC are trusted in any client language and fall back to the first viable option / Yes instead of English keyword matching.
- Anti-AFK resets the client's idle timers directly instead of sending /busy off every four minutes (which also cleared a manually set Busy status). Auto level sync is no longer forced back on at every load; your setting is respected.
- CLI install requests are only accepted for packages staged by the iFate installer (%LOCALAPPDATA%\iFateInstaller\<version>\iFate.zip); other paths are rejected before anything unloads.
- Remove two unreachable combat-engage methods and their constants. Add regressions for the sync policy, the forward-progress watchdog and equivalent-pick ranking. Offline tests cannot certify live combat, movement or NPC behaviour. Retain all earlier release notes.

## [1.8.7-beta] - 2026-11-28
- Fix aetheryte positions used for nearest-destination planning and arrival confirmation. AetherstreamX/Y are world-network coordinates (zero for several Endwalker destinations), not territory positions. Resolve the matching type-3 map marker and invert its texture scale/offset; skip unavailable positions rather than inventing coordinates. Cache resolved positions and use indexed sheet row lookups instead of repeated full-sheet name/ID scans. Verified marker values against the local game data and the published map projection reference.
- Stop owned navigation before a teleport request so an independent path cannot interrupt the cast. Reject combat and foreign-path conflicts without stopping another controller's navigation. Retain the shared native-active-request and observed-arrival guards from 1.8.6.
- Separate repository-helper standard I/O from the CLI installer and stop the recorded helper before replacing its executable. Keep the existing identical-version verification path without unloading the plugin. Retain all prior release notes.

## [1.8.6-beta] - 2026-11-28
- Fix repeated teleport dispatch from farming, vendor, return and break travel. Track an accepted handoff centrally until arrival is observed. Respect Telepo's native ActiveTeleportRequest flag, casting, zone loading, character identity and Lifestream ownership; native rejection cannot fall through to another teleport backend. Pending travel blocks new movement/combat work, including work later in the dispatch frame. Wait through loading, and stop/pause on an unconfirmed bounded handoff instead of retrying indefinitely. No new polling timer or native hook is introduced.
- Bound stationary route recovery to 90 seconds without physical progress, including vnavmesh-unready retries and stuck SimpleMove generation. Actual movement renews the deadline; route replans do not. Encounter and arrival ownership suspend this guard. Stop with an explanatory status when recovery is exhausted.
- Stop treating plaintext journal entries as encrypted Base64. Preserve opaque, unreadable and malformed journal records during retention, apply encryption-policy conversion even when no record expires, and keep already encrypted records without re-encrypting every sweep.
- Exclude artifact/backup C# source snapshots from plugin compilation. Add explicit CLI teleport diagnostics and regression coverage. Preserve all earlier release-note sections. Offline checks cannot certify every live combat/NPC/provider path or eliminate native game crash risk.
- Correct the installer's package path for the build platform/configuration and reject a package whose manifest version does not match the installer. This prevents a freshly built installer from silently embedding a stale ZIP from another output directory.

## [1.8.5-beta] - 2026-11-27
- Fix the live Night's Blessed Missionary failure: an accepted starter dialogue now owns the encounter before participation/bounds recovery or combat dispatch. Keep TextAdvance control through the opening and dialogue-closing transition, wait two seconds after closure, and only then allow sync/recovery/combat. A forced combat request cannot bypass visible dialogue. Opening and dialogue waits remain bounded; a changed dialogue target or timeout releases ownership and pauses for review.
- Explicitly exclude native starter and verified collection turn-in NPCs from combat selection, including cached radar entries. Remember verified interaction roles across handoffs in a bounded character/zone/FATE/actor-scoped session cache. A non-eligible current target no longer prevents switching to the eligible combat focus. Clear the completed NPC target before combat resumes and avoid reopening its completed starter conversation.
- Add a CLI-only npc-continue recovery action for an already-open, in-range dialogue that uniquely matches a live FATE NPC. It continues only that verified conversation, retains the existing farming start/pause state, and releases its temporary control on completion. No simulated input, new native hook or repeating timer is added.
- Fix companion maintenance context: travelling between FATEs and waiting for FATEs now use their respective independent settings. Preserve native action readiness, Greens stock, pending confirmation and bounded retry guards. Add a companion-enable CLI action to enable automatic summon/resummon and the two maintenance contexts without changing the selected stance. That explicit request also permits a bounded sixty-second summon-only attempt while farming is paused; it does not renew an already-active companion or start farming.
- Add regressions for dialogue ownership through FATE start, opening/closure/timeout boundaries, native and remembered NPC exclusion, bounded role memory and character/zone isolation, independent companion contexts and confirmed summon/expiry/resummon behavior. Retain all earlier release notes.

## [1.8.4-beta] - 2026-11-27
- Fix the seven 1.8.3 audit findings. Bound starter-NPC approaches to three attempts, replan after five seconds without movement or a 60-second approach deadline, reject failed destinations and try nearby floor-valid alternatives. Keep native interaction-range confirmation and stop only owned paths. Pause on exhaustion; a busy foreign route is not an NPC approach failure. Reject nonzero foreign FATE IDs and allow zero-ID fallback only for a native-verified starter/objective.
- Add a combat progress watchdog to the existing managed decision path. Detect 30 seconds without an executed-action sequence change, target-health decrease or FATE progress and use the existing bounded provider retry/switch/pause policy. Exclude gathering, dialogue, sync/transition waits, missing enemies, casting, dodges and invalid targets. Keep conservative in-range handling when action telemetry is unavailable. No provider reload, new native hook or repeating timer is added.
- Retry missing native rank replies with at most three requests and ten-second one-shot deadlines. Cancel stale character/request generations and unload callbacks. Keep saved rank/pace, label timed-out refreshes, and provide an explicit retry control.
- Cache BossMod damage/Forlorn strategies only after acknowledged application. Retry rejected batches with a bounded budget, retain accepted overrides when another track fails, and expose degraded strategy status. Add a passive AutoTarget helper to private presets so the owned target-retention track is present without enabling extra pulls. Standard BossMod only; ambiguous Reborn channels remain blocked.
- Persist pending native gold receipts before consumption and acknowledge only after consumer success plus an atomic receipt-journal save. Retain failed deliveries across reload, bound attempts and expose a reviewed-retry control. Roll back failed completion-history saves and keep session credit idempotent when journal acknowledgement must retry. Preserve unreadable journals for review instead of replacing them.
- Prune closed error-log parts on the background writer at part open/rotation: fourteen-day, eight-part and 128-MiB retention budgets, reserving the active part. Keep active/unrelated files; report locked-file pruning failures without closing the active log.
- Add chocobo rank out of 20, current-rank XP/percentage, rank cap and a slim progress bar to the main companion controls and compact overlay. Read the existing companion cache and installed BuddyRank XP rows; distinguish the onion-required cap from maximum rank and unavailable data. Do not summon or feed the companion merely to show progress. Retain every previous release-note section.
- Add regressions for stalled NPC paths, target switching and action-sequence wrap, native reply deadlines, rejected strategy retries, foreign event identities, durable reward failure/reload/idempotency/review, log retention and companion rank/cap formatting. Offline tests and CLI status do not prove every live mechanic or crash freedom.

## [1.8.3-beta] - 2026-11-27
- Fix the stricter geometric NPC range gate introduced with the new interaction transport. The live trace showed repeated approach paths without interaction at Night''s Blessed Missionary for Picking Up the Pieces. Use EventFramework.CheckInteractRange(player, target, 1, false), the same game range query used by AutoFateGrind''s inspected clib integration, for starter NPCs, collection hand-ins/pickups and vendors. Keep native target/availability checks and do not add a hook.
- Remove the additional ActionQueued readiness restriction. Continue requiring the normal player, condition and animation-lock checks, confirmed hard target, accepted native interaction result and owned dialogue before advancing.
- Add on-demand NPC diagnostics for the actual NPC position, hitbox, native interaction range, readiness, attempts/result, path ownership and current blocker. Keep all earlier release-note sections.

## [1.8.2-beta] - 2026-11-27
- Add current-job abbreviation, actual character level, current/required XP, percentage and a slim XP progress bar to the HUD. Hover for exact XP and XP remaining. Reuse the existing resource cache, refresh its character/job identity, and show loading rather than stale progress after a character/job/level change. Zero or unavailable XP requirements are not fabricated as a full progress bar.
- Add current-zone Shared FATE rank/max rank, per-rank gold-clear progress, clears remaining and next-rank ETA, with a slim rank bar and full hover details. Reuse the existing native achievement provider, gold-clear notifications and persisted per-character/per-zone pace; initialize from the current zone and never show another zone/character's cached rank. Mark provisional ETA estimates and show learning/unavailable states honestly. Add no native hook or polling timer.
- Compact the overlay to a font-scaled 420px base width: put Start/Resume and Stop alongside the title, move sorting and Relic controls under ..., combine timer/progress/distance into a single FATE row, reduce padding and shorten long titles/status lines with full hover details. Preserve direction arrows, icons, bonus markers, Go/map actions, currency and hand-in details. Bound the overlay to the viewport and allow vertical scrolling for long lists/small displays.
- Add regression coverage for XP ratios/loading/zero requirements, per-rank gold counts and ETA, four-rank maximum zones and unknown pace. Retain every previous release-note section. Offline layout checks do not establish a visual in-game inspection.

## [1.8.1-beta] - 2026-11-27
- Add Start and Stop controls above the HUD overlay's FATE list, including when no FATE, route or combat is active. Start uses the configured managed farming plan and its existing job/navigation/TextAdvance/safety checks; a paused run shows Resume instead. Disable Start while farming is already running.
- HUD Stop ends the managed farming run and immediately releases routes, combat handoffs, shopping, pending breaks and other owned automation. Do not execute configured end-of-run logout/close/return actions from this explicit stop. Remove the old route/combat-only Stop button to avoid duplicate controls.
- Refresh button state independently of the cached FATE list and retain every previous release-note section. Gameplay clicking/visual validation remains separate from offline build/package checks.

## [1.8.0-beta] - 2026-11-27
- Medium feature update: include bounded automatic combat recovery for standard BossMod and RSR. Release failed handoffs, back off two/five seconds, allow two retries per provider per encounter, try the alternate compatible provider after repeated failures, and pause if both budgets are exhausted. Cover provider loss, rejected activation, wrong-job readiness, lost RSR Auto mode and managed dispatch errors. Recovery defaults on, preserves saved engine choices, never resumes a manually paused/stopped run and never reloads a plugin or adds a native hook. Require RSR to release its active mode before BossMod starts.
- Add clear-speed optimisation, on by default. RSR job planning requests ready burst for Forlorns and sufficiently long-lived targets, avoids extra burst requests on dying single targets, and retains survival/healing/mitigation priorities. Estimate target lifetime from a short health trend, reset it on target changes/healing/stale observations, and do not present this as player DPS. Standard BossMod session strategies use beneficial AoE, preserve the selected target in ordinary AoE optimisation, and delay damage buffs while gathering until the pack settles. Provider rotations retain job-specific skill selection and cooldown/resource checks; no measured speedup is claimed.
- Match AutoFateGrind's owned NPC interaction sequence using iFate's implementation: approach and dismount, wait for readiness/animation unlock, confirm hard target with a 500ms deadline, call TargetSystem.InteractWithObject and check its returned result, then allow a 2.5-second dialogue-opening window. Bound attempts at three, retain the 20-second collection dialogue deadline and two-second TextAdvance request-fill grace, retry failed hand-ins after eight seconds, and wait three seconds for missing objective NPCs. Apply the transport to starters, hand-in NPCs and vendors. Drive confirmed owned starter choices first, then confirmations and Talk; unrelated dialogue keeps context guards. Require inventory reduction and closed dialogue before hand-in success. No AutoFateGrind code or settings are imported.
- Make the main workspace adapt to resizing and font scale: replace the sidebar with named page navigation when narrow, stack overview/map and shortcut layouts, adjust metric/session/category columns, wrap button captions and runtime-setting labels, resize header actions, and retain vertical scrolling when a short window cannot hold everything simultaneously. Reduce the minimum workspace size to 420x360; keep compact and full workspace actions accessible. CLI layout-policy checks do not replace an in-game visual review.
- Improve empty-zone switching with a visible countdown, an immediate (zero-second) option and main zone-picker control. Preserve selected-zone order, party-zone/bonus protection and instance/world options. Bound rejected teleport attempts, skip repeatedly failing destinations until the next confirmed gold clear, and remain waiting when no selected destination is reachable.
- Finish break controls: select city idle, city wandering or saved idle spots; avoid repeating the previous saved spot when alternatives exist; request a single break after the current FATE and finish a break early with return to farming. Retain scheduled FATE-count cadence, random configured duration, unlocked destinations, return deadlines and exclusion of break/travel time from active farming time. Scheduled breaks remain opt-in and manual stop cancels pending break requests.
- Apply selected-FATE Forlorn priority before collection handling, NPC approach and combat-provider dispatch, independently of movement assistance and sidestep early returns. Interrupt an owned collection approach/fallback to fight the Forlorn, while allowing an already open or accepted hand-in dialogue to finish safely.
- Recognize both verified Forlorn BNpcName IDs without requiring the ordinary hostile flag. A matching selected-FATE identity remains eligible beyond its nominal boundary; an unassigned Forlorn must be inside the selected FATE bounds, and an unrelated FATE is never stolen just because it is nearby.
- Keep living, targetable Forlorns eligible despite an earlier gather-path exclusion, suspend tank gathering, and override retained ordinary targets immediately. Treat the priority target as combat for standard BossMod/RSR activation even during a collection objective; release priority when no eligible Forlorn remains.
- On compatible standard BossMod session copies, temporarily disable AutoTarget retargeting and request the current supported rotation's manual target strategy while the Forlorn is alive. Release only owned overrides when priority or the handoff ends. Saved presets remain untouched; do not use BossModReborn.
- Remove the unused legacy engage selector. Add regression tests for identity/boundary matching, unrelated-FATE rejection, path-failure exclusions and target retention/release. Explicit CLI status exports now include observed Forlorns, their identities/eligibility and the selected priority ID without adding a polling timer or native hook.
- Preserve all earlier release notes. Live installation verification confirms version/copy/path only; a successful Forlorn kill still requires a live encounter.

## [1.7.33-beta] - 2026-11-27
- Add optional automatic return after a duty-owned pause. Managed condition changes arm a single delayed framework callback; manual pause/stop, logout, character changes, disabling the option and safety guards prevent automatic restart. A manually paused run never becomes a duty-owned pause.
- Add a once-per-encounter, 60-second standard BossMod collection hand-in fallback after repeated failures. Require at least ten held objective items, confirmed sync, no open dialogue and no previously accepted items. Yield to normal combat if attacked, confirm success through objective-inventory reduction and closed dialogue, and pause on uncertainty. Correct the public strategy name from Handin to Hand-in.
- Add FATE objective-type blacklist scopes for all zones, individual expansions and named zones. Scopes combine and survive reload/profile saves; existing global exclusions remain intact.
- Add optional temporary standard BossMod obstacle maps with an 80m radius, quality/connectivity rejection, a session blacklist and a reset control. Observe the accepted generation task once and handle completion on the framework; do not poll generation status, overwrite existing temporary maps or write persistent BossMod maps. Fall back to normal navigation when the managed completion adapter or public APIs are unavailable. BossMod generation runs on the game framework thread and can briefly affect frame time; it defaults off.
- Add optional tank gathering distance and mob-count limits. Both default off, preserving uncapped detection and default gathering. Limits never prevent Forlorn selection, retaliation or detection of loaded targets throughout the selected FATE.
- Bundle an independently authored iFate FATE combat preset for the 21 standard combat jobs. Install/select through the BossMod combat settings without overwriting an existing preset; actual rotation availability remains provider/job dependent. Temporary strategies use an independently named session copy, preserve saved user strategies, and restore the previous active preset only while iFate still owns the selection.
- Add optional standard BossMod Viper utility Slither gap-closer control: configurable 3-15m minimum hitbox distance, a 20m upper range, hostile-target and dodge guards, and updates only when the requested strategy changes. RSR retains control of its own movement skills; explicit BossMod countdown/manual actions are not suppressed.
- Add policy, persistence and public IPC contract regression coverage. Build/package validation is offline; NPC hand-in, duty return, obstacle quality and Viper behavior still require live gameplay validation. Retain every earlier release-note section.

## [1.7.32-beta] - 2026-11-27
- Apply the Auto FATE Grind 2.25 comparison findings through iFate's independent implementation. Keep standard BossMod/RSR integrations and continue ignoring BossModReborn; no reference configuration or implementation is imported.
- Remove the disconnected pull-toggle/helper from the active UI. Tanks retain uncapped loaded selected-FATE target detection and gather/burn behavior; an optional progress cutoff now stops expanding a pull without disabling combat or attacker retaliation.
- Defer only untouched 0%-progress bonus FATEs above the chosen time threshold, and keep them eligible when no non-deferred FATE is available.
- Add optional duty-ready pause through addon lifecycle notifications, party-territory mismatch/unknown pause, hold-current-party-zone and party FATE-target preference. Forlorn, surviving attackers and active gather targets keep their existing priorities. Duty-ready/party pauses require explicit resume.
- Add independent named farming profiles, character assignments and optional idle login application in Run plan. Profiles never start a run or overwrite transaction recovery, history, commands, finish actions or inventory-maintenance opt-ins. Add shopping-list archive/restore controls that preserve stock targets and reject duplicate active items.
- Add optional between-FATE Thavnairian onion feeding and equipped materia extraction with a per-run extraction budget. Both default off. Persist an intent before acting, verify the character/job/world/territory and native item identity, and require an exact inventory receipt plus companion-cap or equipment-spiritbond confirmation before continuing. Interrupted, reloaded or uncertain operations block further actions until the user reviews the outcome.
- Maintenance uses managed inventory/addon notifications and the existing run state machine; add no polling timer, disk scanner or native hook. Pin these new native maintenance paths to the inspected FFXIVClientStructs 7.57.0.9480 contract and fail closed on a different version. Native gameplay validation remains outstanding; offline tests do not establish a live successful feed or extraction.
- Add regression coverage for bonus/pull policies, party territory, archive restoration, profile isolation, persisted recovery and strict onion/materia receipts. Retain every earlier release-note section.

## [1.7.31-beta] - 2026-11-27
- Continue the engineering audit across cancellation, IPC, navigation, combat ownership, persistence and release tooling. Include file hashes, source coverage, analyzer dispositions, regression results and remaining live-validation limits in the audit evidence.
- Preserve every queued sighting when a batch is cancelled, including its unprocessed tail. A failed persistence/error callback cannot discard the in-memory item. Bound queued diagnostic toasts and timeline payloads, and respect configured danger-cache lifetime with a finite cache size.
- Honour explicit IPC command rejection, execute a rejected waypoint command only once, and try fallback stop endpoints after a failed primary stop. Contain reflection availability failures. Initialize Wrath API methods before the first call, reject empty leases, and avoid missing-provider discovery when Wrath is unloaded. Adaptive selection continues to use only standard BossMod and RSR.
- Respect walking and manual mount suppression. Bound mount-first travel waits and failed teleport retries; continue on foot after the mount deadline. Bound both ground and flight path waits. Stop post-FATE mounting when walking is selected. Remove the unused per-frame mount-catalogue scan.
- Keep full rotation providers in charge of their skills. Apply BossMod strategy overrides only during an active BossMod handoff, require an active BossMod preset to be released before RSR starts, and restore the previous preset when a BossMod handoff partially fails. Retain saved preset selections instead of silently overwriting unavailable names. Request RSR Auto once per confirmed job change independently of the job-planning toggle, and release ended sessions before readiness checks.
- Require the current tracked NPC identity for generic FATE dialogue ownership. Reject incomplete/instructional Shared FATE text as a completed rank. Replace ambiguous fuzzy campaign credit with unique zone/selected-goal identity. Save completion credit and acknowledgement together, roll back on failed persistence, and never invent an inventory-backed relic drop from a FATE clear.
- Normalize null nested learning records, preserve unreadable route-planner files, save route-planner state atomically, and cache empty planner results with settings/progress in the cache key. Fix repeated timeline sync validation/reset state and switch IINACT reconnection from timed probing to plugin-change notifications.
- Validate final avoidance destinations against actual hazards after variation or floor projection. Keep non-emergency melee spacing in attack range. Fix global stop so a failed log, save or provider cleanup cannot prevent remaining stop actions. Restrict global exception observation to iFate-owned failures and drain persistent error logs asynchronously after framework cleanup.
- Export combat-runtime.json on explicit CLI status requests instead of every five seconds, throttle failed anti-AFK attempts, correct the 30-minute diagnostics count, remove placeholder tests, check installed versions in the normal installedPlugins location, and limit archive entry count and extraction-path matching. Retain all previous release notes.
- Keep NPC cleanup from stopping combat/route-owned paths; track the NPC path destination separately so moving NPCs can trigger a real replan. Make single-completion credit transactional as well as bulk credit.
- Correct compact rank labels and catalogue milestones to cumulative totals. Correct scaled map projection and restrict player markers to the displayed territory/map. Guard Yo-kai equipment/container slots and local-character pointers before native reads.
- Complete pause, finish and logout cleanup independently of optional save/provider failures. Use actual between-FATE distance for same-zone route chains. Remove unused fabricated planner data and tests that silently passed without production coverage.
- Provision official Dalamud CI dependencies, fix package output paths, build/test the full solution, and publish/verify the portable installer in release CI. Replace the broken hosted runtime smoke workflow with explicitly offline contract checks; retain all previous release notes.
## [1.7.30-beta] - 2026-11-26
- Audit fixes: run all asynchronous unload cleanup on the framework thread, unwind partially constructed services/listeners, and continue cleanup if a provider fails. Retain the rooted native achievement hook and reset its initial request on character changes/logout; tag queued replies with the observed character.
- Preserve journal encryption and retention preferences at startup, pass encryption into the journal writer, refuse plaintext fallback when encryption fails, bound deferred entries and flush them at disposal. Preserve unreadable combat-learning data, report failed writes and replace learning files atomically before acknowledging migration.
- Bound persistent error logging and record overloads. Process-wide first-chance exception tracing is now opt-in rather than enabled for every game exception. Keep reported plugin errors logged by default.
- Remove timer-based self-audits and the legacy disk chat-log scanner; native FATE reward and managed chat events remain. Wake CLI request handling through file notifications instead of checking the filesystem every second.
- Publish complete CLI/install replies atomically so file-notification consumers cannot observe truncated JSON. Keep exact-FATE targets in radar regardless of their distance from the FATE centre, and prevent excluded unreachable targets from overriding the eligible target set.
- Classify Shared FATE rank schedules by territory ID, independent of client language. Correct every mapped job/base-class avoidance profile and remove duplicate boss detection.
- Preserve stopped automation when migrating older settings. Repair explicit null configuration collections before migration/runtime use.
- Use the installed typed native Telepo contract for actual teleport handoffs instead of pointer reflection. Apply the full shared archive validation before live installation, including duplicate paths and expanded-size limits.
- Make build-to-dev deployment explicitly opt-in and retire scripts that copied plugins into the Dalamud hook directory. Normal releases use the existing installedPlugins installer. Retain all previous release notes.
## [1.7.29-beta] - 2026-11-26
- Fix the captured stuck confirmation: the game asks to exchange gemstones for the following item and renders the item separately, so requiring its name in PromptText prevented iFate from confirming its own purchase.
- Confirm only a fresh pending iFate transaction after verifying the visible gemstone shop, exact item row and unit cost times quantity, unchanged funded wallet, expected new confirmation and transaction age. Block new purchase callbacks while another visible confirmation exists. Do not accept arbitrary Yes/No prompts or depend on TextAdvance for shop purchase confirmations.
- Handle pending purchase confirmations before re-opening vendor menus, including while the modal makes the shop temporarily not ready. Continue to require both inventory gain and currency spending before recording success.
- Fix the shared native button helper to deliver the component's registered event, matching the inspected AddonMaster implementation, instead of requiring MouseClick event 9. Respect disabled buttons; no forced enabling is used.
- Keep CLI status/install handling available before the logged-in runtime gate, so the installer can communicate at the title/login screen too. Add nine regression cases for owned, hidden, unrelated, mismatched, stale, unaffordable and already-changed transactions. Preserve every previous release note.

## [1.7.28-beta] - 2026-11-25
- Add the exact visible NPC confirmation prompt to CLI/runtime diagnostics so purchase confirmations can be distinguished from collection hand-overs without assuming that TextAdvance handles arbitrary Yes/No windows. Preserve all earlier release notes.

## [1.7.27-beta] - 2026-11-25
- Fix NPC dialogue processing treating hidden loaded/ready addons as open windows. Require actual visibility before prioritizing Talk, request or choice callbacks, matching the visibility check in TextAdvance's installed and upstream ExecSkipTalk executor.
- Apply the visibility check to FATE dialogue lookup, collection hand-in processing and TextAdvance scope retention. Report per-addon visibility so an open Talk window can be distinguished from choice menus and hidden cached addons.
- Preserve all earlier release notes.

## [1.7.26-beta] - 2026-11-25
- Diagnose the live NPC dialogue blocker: TextAdvance was globally disabled while iFate was stopped, despite talk-skip being enabled and no pause blockers. Add an explicit CLI action using TextAdvance's documented /at enable command, without changing normal scoped-control behaviour.
- Distinguish general dialogue readiness from readiness for iFate-owned external control, and report when releasing iFate's scope leaves TextAdvance globally disabled. Preserve all previous release notes.

## [1.7.25-beta] - 2026-11-25
- Fix NPC dialogue detection depending on a ten-second target timestamp and TextAdvance scope release depending on that filtered result. Retain external control while the actual Talk/choice/Request dialogue is open, including after the FATE interaction reference clears.
- Follow TextAdvance's published IPCTester readiness contract: verify IsEnabled, !IsPaused, external control and the requested talk-skip/request-fill/hand-over flags after acquiring control and before owned dialogue actions. An accepted control request alone is no longer reported as operational readiness.
- Read TextAdvance.StopRequests through Dalamud's shared-data API to identify blocking plugin names without clearing their requests. Report disabled/paused/feature-disabled states precisely; release iFate's scope if readiness fails.
- Acquire verified TextAdvance control for iFate's vendor NPC conversation as well as FATE NPCs, retain it for the active vendor workflow, and expose before/controlled/after readiness and dialogue visibility in CLI/runtime diagnostics.
- Verified against current NightmareXIV/TextAdvance source and locally installed 3.3.0.1 executor code. Add regression coverage for paused/disabled/missing readiness endpoints and scope retention during long/open/completed-FATE dialogue. Preserve all previous release notes.

## [1.7.24-beta] - 2026-11-25
- Register the TextAdvance live contract check in the CLI action allowlist so the real external-control request and release can be validated. Preserve all earlier release notes.

## [1.7.23-beta] - 2026-11-25
- Require loaded TextAdvance external-control IPC before starting automated farming. Keep the iFate UI available to explain missing dependencies and add TextAdvance status, source and installation-repository links to Plugins.
- Use the same external-control capabilities as installed Auto FATE Grind: nullable EnableTalkSkip, EnableRequestFill and EnableRequestHandin set true, requested through TextAdvance.EnableExternalControl under the independent iFate scope. Honor a false response instead of claiming ownership when another plugin controls it.
- Acquire for objective NPC interactions and collection FATEs. Give TextAdvance the existing two-second request-fill grace before iFate's bounded fallback. Retain inventory/dialogue confirmation and release control after the encounter/dialogue, stop, pause, territory change, logout and plugin unload; do not change global TextAdvance settings.
- Track TextAdvance availability through Dalamud plugin-change notifications and cached IPC readiness, without a background dependency poll. Add live CLI contract checking, runtime diagnostics and regression tests for requested capabilities, rejected ownership, missing IPC and scope cleanup.
- Preserve all previous release notes.

## [1.7.22-beta] - 2026-11-25
- Fix tank gathering stopping at the first retaliating FATE mob. During the gather stage, pursue eligible unengaged mobs from the selected FATE while retaining existing attackers for the held pack; do not pull unrelated mobs.
- Add explicit gathering/burning stages. Settle for the selected provider's full job AoE rotation when the available pack is gathered, health falls below the pull threshold, or a 20-second gather window expires with mobs engaged. Finish the held pack before chasing a new wave, avoiding endless movement through fresh spawns. No arbitrary mob-count cap.
- Use the game's boss objective icon instead of a broad combat-module classification to suppress tank gathering on actual boss objectives. Allow ordinary collection/defense packs; suspend gathering for the current collection turn-in batch without leaking that restriction into later FATEs.
- Preserve highest-priority Forlorn targets, outside attackers, emergency health handling and sidesteps. Add pull-stage diagnostics and regression coverage for first aggro, complete pulls, new spawns, enmity changes, health, unrelated mobs, bosses and turn-in holds. Preserve all previous release notes.

## [1.7.21-beta] - 2026-11-25
- Complete iFate's independent collection FATE NPC hand-in sequence: clear current attackers, stop combat ownership, approach the objective NPC, dismount, open dialogue, select the turn-in option, fill the single-item Request slot, hand over, advance remaining dialogue, then confirm the expected item count decreased and all dialogue closed for two seconds.
- Keep the owned NPC dialogue active after inventory decreases or the completed FATE disappears; do not mount, start a new route or reopen the NPC while post-hand-in dialogue is unfinished. CLI stop remains responsive throughout.
- Bound NPC approach and dialogue attempts, retry rejected/closed-without-handover interactions, and pause if accepted items leave a stuck dialogue. Cancel ownership if the target changes, the NPC is lost, or combat interrupts. Stop tank gathering when a turn-in batch is ready; include final partial batches near expiry.
- Enable the configured collection flow for legacy FATE automation as well as managed runs. Add collection-stage diagnostics and regression tests covering the complete dialogue lifecycle, missing/rejected dialogue, acceptance followed by stuck dialogue, and successive batches.
- Reference the locally installed Auto FATE Grind 2.25.0.0 flow; its advertised GitHub source URL returned 404. Do not import Auto FATE settings or add a dependency on its runtime. Preserve every previous release note.

## [1.7.20-beta] - 2026-11-25
- Fix rerunning the live installer for the exact installed version: Dalamud replaced and then removed the same version folder, leaving its registered DLL missing. Verify all packaged files and return already installed before requesting any unload or reinstall.
- Add a second same-version guard inside iFate's native install bridge. An identical package is a no-op; changed files under the same version are rejected before host replacement. Use a higher version for changed releases.
- Add file-integrity regression coverage for normal installed manifests and modified installed files. Restore the affected normal installation and preserve rank/ETA settings and all prior release notes.

## [1.7.19-beta] - 2026-11-25
- Share lateral dodge handling between live FATE combat and post-FATE retaliation. Check hostile casts beyond the selected target; prioritize detected area attacks over pursuit, holding position and casting. Keep safe committed destinations and choose a new random 1-3 metre edge clearance for each new dodge, including player hitbox.
- Include small detected area attacks and full caster hitbox in source-centred area estimates. Check both lateral destinations against overlapping hazards and viable floor positions; report when no safe lateral point/navigation is available. Targeted unavoidable hits and attacks with unavailable geometry cannot be guaranteed dodgeable.
- Make Install-iFate.exe support first-time installation on other Windows x64 PCs with XIVLauncher/Dalamud API 15. Resolve user folders dynamically, allow custom launcher/plugin/config paths, and install normal plugin files plus repository registration while the game is closed, retaining host settings and a backup.
- For a running game without an iFate bridge, serve the packaged local repository and show the standard Dalamud first-install steps instead of claiming a successful live load. Existing supported live upgrades continue through Dalamud unload/install/load and verify exact loaded path/version and one normal copy.
- Validate embedded archive paths, duplicate entries, required dependencies and API/version; check exact repository identity and served package/icon. Support plain and typed host repository lists, guard concurrent installers, and support custom normal plugin directories when restarting the repository helper.
- Add installer portability/archive and per-cast dodge-clearance regression tests. Preserve all previous release notes.

## [1.7.18-beta] - 2026-11-25
- Fix retaliation stopping when a FATE reward arrives while surviving mobs still attack the player. Interrupt post-FATE mounting and next-FATE routing, select the actual attackers, and reuse the selected standard BossMod or job-validated RSR Auto provider until those attackers die.
- Keep retaliation ownership independent of the completed FATE; retain attackers that switch targets and avoid pulling uninvolved mobs. Release the defensive provider on stop, pause, unload, logout, death or territory transition.
- Retain the per-character/per-zone rank progress and ETA persistence introduced in 1.7.17. Preserve all earlier release notes.

## [1.7.17-beta] - 2026-11-25
- Persist native Shared FATE rank totals and measured gold-clear pace separately for each character and territory. Retain progress and ETA through plugin reloads, zone changes and long breaks, showing the saved values while requesting fresh server progress.
- Update saved progress and pace after each changed native achievement reply. Duplicate replies do not restart timing or add samples; a long gap preserves the prior estimate until another usable interval is measured.
- Keep rank refresh event driven after gold rewards and fix a completion arriving alongside an already-queued reply being skipped. No periodic achievement polling or additional native hook.
- Add regression tests for serialization/reload, successive gold clears, independent characters/zones, breaks, duplicate/invalid replies and rank boundaries. Preserve all previous release notes.

## [1.7.16-beta] - 2026-11-25
- Correct native FATE reward medal mapping: native gold index 0 differs from the saved completion-rating enum. Retain success checks and duplicate-result protection.
- Refresh native server achievement progress after observed FATE completions independently of chat medal detection. Coalesce queued requests without periodic achievement polling.
- Show a provisional rank ETA after the first observed gold clear and retain recent confirmed gold-clear pace across reloads. Preserve all earlier release notes.

## [1.7.15-beta] - 2026-11-25
- Detect successful gold FATE results from typed AgentFateReward data during managed FateReward addon setup/refresh events. Copy native result identity, medal and success into managed snapshots, then deliver on the framework thread. No additional native hook or recurring reward scan.
- Deduplicate setup/refresh notifications, resolve the completed FATE by native ID, and refresh server achievement rank progress after a confirmed gold result. Do not infer gold from gemstone amount, nearby event disappearance, or generic completion text.
- Fix existing-completion gold upgrades crediting only collection FATEs; credit ordinary managed/legacy sessions through the same deduplicated session counter. Keep English system-message detection as fallback, excluding player-sent chat.
- Add native reward diagnostics and regression coverage for medal/success filtering, duplicate addon events, successive occurrences and duplicate session credit. Stop farming before future installer handoffs. Preserve all previous release notes.

## [1.7.14-beta] - 2026-11-25
- Add a self-contained Windows x64 Install-iFate.exe for normal installedPlugins/iFate/version deployment through Dalamud's own installer and load lifecycle while the game stays active. Preserve settings and resume a previously active managed run after the handoff.
- Validate the embedded package hash, API level, plugin identity and archive paths before unloading. Detach the old copy, disable legacy dev startup/reload, and replace its registration with one normal plugin using the same profile identity.
- Include a loopback-only repository helper for the normal plugin's repository association, icon and local package. The normal plugin starts its helper when needed; no Windows startup or game injection is used. Live installation requires an existing loaded iFate install bridge; it does not bootstrap code into an arbitrary game process.
- Preserve all previous release notes.

## [1.7.13-beta] - 2026-11-25
- Fix the FATE-rate card's readiness check: use elapsed active time instead of requiring a positive rate, so zero completions correctly show 0.0 per hour after one minute.
- Replace the long, awkwardly wrapped waiting message with Calculating... during the first minute and No session when no session exists. Retain all earlier release notes.

## [1.7.12-beta] - 2026-11-25
- Show selected shopping-list item names in purchase-priority order on Overview instead of only an item count; display a clear prompt when the list is empty.
- Add iFate's independent Shopping list workspace page and an Overview shortcut. Select from its searchable gemstone catalogue, set carried-stock targets, and move orders up/down to choose priority. Zero means repeat buying; owned or learned collectibles are skipped. No Auto FATE Grind settings or list are imported.
- At 1,500 gemstones, block new FATEs, wait until combat/casting ends, release the current combat/travel handoff, and visit a reachable vendor for the user's selected items. Preserve the managed run and its counters. Missing selections or unreachable/unaffordable orders pause with a reason rather than buying arbitrary items.
- Verify purchases against both inventory increases and the gemstone debit; retain currency-shop, inventory-space, stack-size, reserve and budget checks. Keep the cap detour active after the balance drops, return to the original zone and resume FATE selection. Cap detours override Stop after trading; explicit stop/pause still cancels them.
- Remove the old cap handler that stopped farming and issued Return home. Migrate the trade threshold to 1,500 and the default to resuming; lower thresholds remain optional in settings.
- Add cap-transition and inventory/currency-confirmation regression coverage. Add shopping diagnostics; full live purchase/return validation still requires a selected item and sufficient currency.
- Refresh only iFate's cached plugin-installer icon placeholder on load. Keep the dedicated 512x512 image at the verified dev-plugin images/icon.png path, also included in the package.
- Retain all previous release notes.

## [1.7.11-beta] - 2026-11-25
- Keep the collapsed main window fully opaque, including its zone-name title bar. Idle transparency applies only while expanded.
- Read collapse state and actual window bounds before drawing so the collapsed title bar stays visible when content drawing is skipped, and hover detection follows the compact window rather than the previous expanded area.
- Preserve every previous release entry.

## [1.7.10-beta] - 2026-11-25
- Enable standard BossMod independently of the shared BossMod.* IPC namespace. Verify that /vbm belongs to the BossMod assembly, use its ar set/clear commands, and confirm the resulting active preset. Read preset/module state from that same command's captured rotation manager; fail closed if the installed command shape changes.
- Standard BossMod remains usable while Reborn is loaded without commanding, unloading or changing Reborn. Existing shared IPC paths retain their exclusion guard; standard command transport takes precedence.
- Repair incompatible preset selections using an existing active standard preset or the available Questionable preset. Skip legacy rotation preset controls unsupported by standard BossMod. Turn RSR off before starting the BossMod handoff.
- Add standard-provider diagnostics and CLI configuration to enable BossMod with its Questionable preset. Preserve all previous release notes.

## [1.7.9-beta] - 2026-11-25
- Add verified installation repository URLs and upstream source links to Plugins for vnavmesh, standard BossMod, Rotation Solver Reborn and optional Lifestream. Provide Copy repository URL and Open source buttons plus installation guidance.
- Remove BossMod Reborn from manifest discovery, plugin listings and combat branding. Standard BossMod is the only BossMod provider supported by iFate; retain the shared-channel safety exclusion so commands cannot accidentally reach the other fork. Adaptive remains standard BossMod or RSR.
- Correct dependency guidance: iFate manages its own companion stance and upkeep, without requiring a BossMod helper. Retain all previous release notes.

## [1.7.8-beta] - 2026-11-25
- Add companion stance selection directly to Overview, shared with companion settings: Automatic, Free, Healer, Defender, Attacker and Leave unchanged.
- Apply the native BuddyAction immediately to a living summoned companion. Manual selection works independently of the farming run and automatic summon/renew settings; it does not consume Greens or summon a companion. Persist the preference so maintenance does not undo it.
- Display the actual native stance and distinguish command acceptance from game-confirmed completion. Report absent/restricted companions, rejection and unconfirmed changes after five seconds. Preserve safety checks for loading, death, cutscenes, duties, casting and mounting.
- Remove the unused legacy stance handler/control; retain a single companion service. Add CLI stance validation through the same handler and confirmation/timeout regression coverage. Retain all previous release notes.

## [1.7.7-beta] - 2026-11-25
- Show the current zone name in the main title bar (including collapsed mode), label it clearly on Overview, and name the zone beside Shared FATE rank progress. Preserve the stable window identity and saved layout.
- Restore native ReceiveAchievementProgress rank detection at the user's request. Root the detour explicitly before enabling the hook; detach and dispose before releasing its root. If detachment fails, retain the root rather than leaving native code referencing a collectable delegate. Async unload detaches on the framework thread.
- Call the game's original achievement handler once. Queue validated known-zone replies for framework-thread delivery; no UI subscribers run inside the native detour. Bound reply storage to the known achievement IDs, clear character data on logout/change, and make disposal idempotent.
- Request rank progress once on zone entry or first use, then invalidate after a confirmed gold completion. Use the typed native achievement request instead of numeric ExecuteCommand. No periodic rank-query retries; current-zone rank no longer requires opening Shared FATE. Remove the redundant text-node traversal from rank updates.
- Adaptive now considers standard BossMod and RSR only. Migrate the selected backend to Adaptive once. Keep the existing serialized BossMod enum value for configuration compatibility, but label it BossMod.
- Exclude BossMod Reborn from command routing: both forks share BossMod.* IPC, so block BossMod calls whenever Reborn is loaded and use RSR instead. This does not unload or change Reborn itself.
- Add callback-root lifetime/failure-path and provider-identity regression tests. Preserve every previous release entry and the collapsible workspace.

## [1.7.6-beta] - 2026-11-25
- Enable the standard title bar and collapse arrow for the main workspace, including LCARS. Collapsing hides the window contents while framework-driven automation continues; expand through the title-bar arrow.
- Fix stale 1.6 branding in the LCARS and standard workspace headers; show the loaded build version automatically.
- Use actual Rotation Solver Reborn Auto mode at initial handoff and recovery; remove the Manual-mode override previously used for focused targeting. RSR controls automatic action targeting; iFate continues encounter selection, priority target requests and movement. Auto's own target selection can differ from iFate's requested target.
- Require an enabled, valid RSR rotation supporting the current class/job. Wait during job transitions, stop mismatched autorotation, and resume Auto once the matching rotation is ready.
- Delegate the complete job rotation to RSR, including abilities, burst, AoE, mitigation and healing where supported and enabled. No iFate skill whitelist or forced skill sequence; RSR retains level-sync, unlock, cooldown, resource, combo and situational checks. Not every skill is appropriate or available in every fight.
- Runtime diagnostics report rotation job, total provider job actions and disabled action names. Existing ability, burst and defense settings were checked as enabled; saved RSR configuration is preserved.
- Retain all previous release notes.

## [1.7.5-beta] - 2026-11-25
- Detect loaded selected-FATE enemies across the whole encounter without the pull-distance acquisition cap; shared pursuit moves into attack range. Remove the obsolete reach control.
- Apply progress-aware stall recovery to committed sidesteps and clear dodge/progress state on movement reset.
- Consume malformed CLI requests once, publish combat snapshots atomically, and back off export failures.
- Update default Dalamud hooks to installed 15.0.4.1, enable NuGet vulnerability auditing, and update reproducible build/test tooling. Explicitly reference game-compatible Newtonsoft.Json in tests rather than relying on the test SDK transitively.

- Validation: 391 automated tests passed; Release build completed with zero warnings/errors; runtime test-coupling and package checks passed. NuGet reported no known vulnerabilities for the solution at audit time.
- Live observation: one iFate copy loaded and Hard Slash executed after reload. This is limited field evidence, not certification of every gameplay path. Enemies outside the game-loaded object set cannot be detected.
- Release history is retained in full and displayed from the embedded changelog in the main workspace.
## [1.7.4-beta] - 2026-11-25
- Prioritise living targetable Forlorn and Forlorn maidens in the active FATE. Use verified BNpcName IDs 6737/6738; exclude the unrelated Haam Forlorn. Retain a selected Forlorn until invalid, then resume retaliation/gathering.
- Each new sidestep chooses random clearance from 1 to 3 metres beyond the telegraph edge, including the player's hitbox. Retain a healthy dodge destination and hold safely until the cast ends, avoiding retreat/approach oscillation.
- Correct line telegraph detection for close enemies: Leafcutter (16199, CastType 4, EffectRange 14, XAxisModifier 4) must remain a line instead of falling back to a 14m circle. Use half the XAxisModifier as half-width, matching installed BossMod's AIHintsBuilder.
- Revalidate RSR focused target ownership as well as whether autorotation is active; recover if another controller switches modes or permits free targeting.
- Extend diagnostics with actual last action/GCD, elapsed time since execution, rotation validity, GCD state and an optional 20-second action trace that restores the provider's previous trace setting.
- Add sidestep overlap, perpendicular movement, clearance range and Forlorn priority regression tests.

## [1.7.3-beta] - 2026-11-25
- Restore the full zone picker as Zones in the main workspace: search, expansion and unlocked-only filters, use-current-zone, selection and ordered visits.
- Add Run plan to main navigation and Overview shortcuts for zone selection and goals/limits.
- Audit former Farming dashboard/tool features: session statistics, live/skipped FATEs, goals and limits, finish actions, gearsets, travel, supplies/repair, vendors, breaks, companion, alerts/recovery, persistent run controls, history/export, dependencies, console and release notes all remain accessible in the main workspace.
- Preserve existing selected zones and visit order; the separate Farming dashboard remains removed.

## [1.7.2-beta] - 2026-11-25
- Repair RSR Engine.Data operating-mode and special-command IPC compatibility. Use focused manual overrides that allow unengaged enemies while retaining iFate target ownership.
- Remove camera visibility from FATE enemy eligibility; unify initial engagement with active pursuit and verify selected targets.
- Add uncapped observed-enemy tank gathering, bounded unreachable-target recovery and survival holds.
- Prioritise attacking hostiles until death, including non-FATE attackers; suspend gathering while defending and suppress redundant sub-yard approach paths.
- Adopt the current FATE when attacked during a route so combat cannot remain blocked waiting to mount.
- Add native-state Chocobo companion management with bounded request retries, actual duration confirmation, stock warnings, renewal, configurable stance and lifecycle controls.
- Add current-zone Shared FATE rank, progress and measured ETA using supported managed addon events. No rank polling or native achievement detour; open Shared FATE once to populate data.
- Fix the crash path involving a garbage-collected ReceiveAchievementProgress delegate by removing iFate's achievement hook entirely.
- Remove the separate Farming dashboard; retain the main workspace, automation settings and compact HUD. Add 90% idle transparency with full opacity during interaction.
- Add five-second alternate landing recovery with landability/mesh/boundary checks and bounded retries.
- Add dedicated iFate plugin icon, reproducible CLI artwork generation and package verification.
- Remove the duplicate legacy installed copy, preserving backups; retain one enabled main dev installation.
- Automated results and live coverage are recorded separately in the implementation report. Summon/renewal, large-pack and landing-failure field cases still require live validation.

## [1.6.4] - 2026-11-16
- Corrected Lifestream teleport IPC argument types and acceptance handling; added busy/argument checks and contract tests.
- Normalized null farming setting strings/collections/entries so corrupted settings cannot crash the run UI.
- Paused phantom-job restoration while another automation owns the character and clarified blocked-start feedback.
- Audited 352 tests and 29 live UI configurations successfully. Genuine map textures, catalogue data and ready provider connections checked; field gameplay transactions were not executed.

## [1.6.3] - 2026-11-16
- Removed the Penumbra opacity guard and all iFate wiring, helper policy and tests for that guard at user request.
- Shared opacity is now repaired in the installed Penumbra Luna renderer itself, independently of iFate. Verified at 1.0 for 544 frames with iFate unloaded.

## [1.6.2] - 2026-11-16
- Traced the global plugin-opacity leak to Penumbra's Luna.WindowSystem.Draw callback (1.0 to 0.13989002 every frame).
- Added a targeted managed opacity boundary around that callback. Its original global alpha is restored in finally, preserving balanced local fades and unrelated callbacks. Reattaches when the Penumbra UI builder changes and removes itself cleanly on iFate unload.
- The protection runs independently of whether the iFate window is open, while iFate remains loaded. No Penumbra DLL/config or mod collections were altered.
- Live verification: 739 leaks blocked; shared alpha remained 1.0 across 601 sampled frames. New policy tests cover failure cleanup, balanced fades and callback order.

## [1.6.0] - 2026-11-16
- Added an LCARS-inspired default appearance across the workspace, farming dashboard and compact control panel: curved amber header, pastel section bands, numbered navigation and pill controls.
- Added opaque black/navy panels and high-contrast text; colors/style remain scoped to iFate.
- Added an Appearance toggle to restore the previous interface and its saved color/light preferences.
- Existing gameplay actions and genuine maps are retained. Release build and archive validation passed; live visual inspection is pending deployment.

## [1.5.0] - 2026-11-16
- Added cactbot text timeline imports with line-specific validation, hidden events, labels, durations, sync windows, legacy/netregex sync, jumps, forced loops and wipe resets.
- Added a bounded IINACT IPC combat-log feed with no network server or raw-log persistence. Timeline parsing/file reads run off the game thread. Profiles are scoped to a territory and support mechanic alerts, job filters and capability-checked RSR requests during iFate-owned combat.
- Added a coming-up list and background file/paste import UI. JavaScript trigger and translation files are not executed.
- Added explicit-start Occult knowledge-crystal buff upkeep using unlocked phantom jobs, including Freelancer's combined buff where unlocked; status changes are verified before continuing.
- Added nearby coffer collection with path ownership, retry delays, timeouts and combat/controller interruption.
- Persisted original phantom-job recovery before each owned switch, including cleanup recovery after reload. Manual job choices are preserved.
- New automation options default off. All 60 sampled upstream timeline files parsed; core/service/persistence tests validate policies and contracts. Actual Occult buff/coffer actions still need field validation.

## [1.4.0] - 2026-11-16
- Added optional Gysahl Greens restocking at Bango Zango, with carried-stock target, gil reserve, bag-space limits, item/currency confirmation and return travel.
- Added guarded Lifestream instance switching and selected-world rotation within the home data centre, with travel ownership, timeouts and arrival verification.
- Added editable per-job/FATE combat reactions for HP, statuses, enemy casts and elapsed FATE time. Alerts work with every engine; special action requests are capability-checked RSR requests. Emergency job-planner responses can preempt them.
- Added live Occult Critical Encounter tracking, state/countdown/participant readouts, genuine-map markers and manual navigation. Encounter registration remains manual.
- Fixed fixed-position routes incorrectly requiring a live FATE at arrival, and made new Lifestream travel requests require a successful idle-state read.
- Optional purchasing, travel and reactions default off. Source is independently implemented using documented interfaces; no upstream implementation is bundled.
- Build/unit/contract checks do not establish live purchase, instance/world transfer or Occult combat success.

## [0.2.7] - 2026-11-15
- Added explicit-start farming plans with completion, active-time, level, gemstone-balance, inventory-item and tracked-campaign goals.
- Added pause/resume, finish-current-FATE stopping, selected-zone rotation, completion quotas per zone, Twist of Fate retention, FATE filters/exclusions, and gearset level-cap queues.
- Added named-food/medicine upkeep with HQ preference, self-repair and a configurable mender fallback.
- Added configurable gemstone-vendor trips and shopping lists, bounded quantities, currency checks, inventory confirmation and return to the farming zone.
- Added bounded run history and /ifate start, pause, resume, stop, and stop soft commands.
- New run features do not start automatically or change existing combat-engine settings. Vendor and consumable features require explicit configuration.
- Source was independently implemented; Auto FATE Grind/FATE Autopilot was used as a behavioural reference. No upstream source was copied.
- Build and automated tests validate structure and deterministic policies; live travel, repair and shop flows still require in-game validation.

# Changelog

## Unreleased

- Removed temporary `ThirdPartyStubs/DalamudStub` test stub and project reference.
  - Deleted stub source and project files; updated test project to stop referencing the stub.
  - Removed leftover build outputs (`bin/` and `obj/`) from the removed stub to avoid accidentally packaging test artifacts.
- Removed collector publishing, local history stores for collector data, and related tests.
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
- Removed collector publishing and local history stores for collector data.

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

## 1.7.0-beta (2026-11-25)
- Repair installed RSR Engine.Data IPC resolution and retain backend action ownership.
- Dynamic uncapped tank gathering, target pursuit and bounded stall exclusions.
- Native-state Chocobo maintenance, settings and diagnostics.
- Current-zone Shared FATE ranks and measured ETA.
- Five-second alternate landing recovery and idle 10% opacity.
- See docs/combat-companion-1.7.0.txt for verified contracts and limits.




