# iFate 1.8.3-beta: engineering audit and AutoFateGrind comparison

27 November 2026 · CLI and filesystem only

## Verdict

The current release builds and passes 626 offline tests, but it is not ready to certify as fully complete or behaviorally equivalent to AutoFateGrind. This audit identifies two P1 reliability gaps, four P2 failure paths and one P3 retention issue. No new native-crash cause was reproduced. Findings below are open; this was an audit, not a repair/deployment release.

## Scope and provenance

- Current owned C#: 407 files, 48,237 lines, 331,032 syntax nodes; zero parse errors.
- Hash reconciliation against the retained 1.7.31 manual audit: 324 unchanged, 48 changed and 35 new files. Prior manual coverage applies only to unchanged hashes. This pass traces high-risk execution paths; it does not claim a fresh human reading of every changed line.
- Included plugin, Core, Runtime, installer, offline tests and development stubs. Generated output, ignored scratch/reference clones and third-party implementation internals are excluded from the owned-source claim. Test/stub code is not live validation.
- Comparison reference: installed AutoFateGrind 2.25.0.0, decompiled read-only. DLL SHA256: 799680525D2D6DA297397D2FA3307AEA33D7C66A234443BB9CFFF4F9BD399EFA. No code/settings imported. This labels the installed reference, not an unverified claim that it is the latest public release.
- 42 workflow groups and all 139 reference settings are recorded in the companion JSON/CSV. Related-code mappings and implemented features do not imply identical behavior or verified live parity.
- Existing repository changes and prior release notes are preserved. No live installation, gameplay start, NPC interaction, item purchase or inventory action was performed.

## Open findings

### F01 · P1 · Starter NPC approach has no local deadline or failed-location budget

**Trigger:** The NPC is loaded and targetable, but every accepted navigation path ends outside the native interaction range, or the same path remains active without useful progress.

**Impact:** The starter flow keeps rerouting instead of spending one of its three interaction attempts. An inactive-backend interaction can consume its 450-second session lifetime; the generic timeout does not provide a local alternate-point policy or a session blacklist. This is a remaining mechanism for repeated walking and failure to activate an NPC FATE, not proof that the 1.8.3 live attempt failed.

**Source:**
- [Windows/MainWindow.NpcFateActions.cs:180](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.NpcFateActions.cs:180)
- [Windows/MainWindow.NpcFateActions.cs:223](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.NpcFateActions.cs:223)
- [Services/FateAutomationService.cs:201](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Services/FateAutomationService.cs:201)
- [FateConstants.cs:36](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/FateConstants.cs:36)
- Reference: [AutoFateGrind.Core.Tasks/AutoFate.cs:707](C:/Users/kama7/Documents/Codex/2026-11-25/files-pasted-by-the-user-ifate/work/autofate-comparison/installed-2.25.0.0/AutoFateGrind.Core.Tasks/AutoFate.cs:707)
- Reference: [AutoFateGrind.Core.Tasks/AutoFate.cs:751](C:/Users/kama7/Documents/Codex/2026-11-25/files-pasted-by-the-user-ifate/work/autofate-comparison/installed-2.25.0.0/AutoFateGrind.Core.Tasks/AutoFate.cs:751)

**Comparison:** AutoFateGrind bounds the starter walk at 60 seconds and its final interaction-range approach at 20 seconds, with movement stall cancellation and failed-FATE deferral. Its native interaction-range test now matches iFate 1.8.3.

**Recommended repair:** Give each NPC approach an encounter-scoped progress deadline; record rejected mesh destinations, choose a different game-valid approach point, then pause/defer after a finite budget. Keep native range confirmation and ownership-safe stops.

**Verification:** Source-confirmed control-flow gap. Add a runtime-coupled regression for path accepted -> completed outside native range -> no progress, and validate an actual starter conversation in game.

### F02 · P1 · Combat recovery does not detect a healthy-looking provider that makes no progress

**Trigger:** A provider stays available, reports the correct job and Auto/rotation-active state, and throws no exception, while the player fails to engage or produce combat progress.

**Impact:** Recovery has no failure signal for this case. The active-provider dispatch returns before the generic 450-second interaction timeout, so that timeout is not a watchdog for an armed backend. Movement stall recovery alone does not establish that the rotation is attacking.

**Source:**
- [Services/FateAutomationService.cs:156](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Services/FateAutomationService.cs:156)
- [Windows/MainWindow.CombatRecovery.cs:10](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.CombatRecovery.cs:10)
- [Windows/MainWindow.RotationSolver.cs:158](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.RotationSolver.cs:158)
- [Windows/MainWindow.BossMod.cs:272](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.BossMod.cs:272)
- Reference: [AutoFateGrind.Core.Tasks/AutoFate.cs:2272](C:/Users/kama7/Documents/Codex/2026-11-25/files-pasted-by-the-user-ifate/work/autofate-comparison/installed-2.25.0.0/AutoFateGrind.Core.Tasks/AutoFate.cs:2272)

**Comparison:** AutoFateGrind observes FATE-progress changes and, after 30 seconds without progress, bounces the preset up to three times when not actively pulling and either out of combat or without a reachable target. It also abandons specified out-of-combat stalls. This is not an all-purpose in-combat DPS watchdog either.

**Recommended repair:** Feed confirmed action/target-health/FATE-progress signals into a bounded encounter watchdog. Exclude dialogue, gathering, travel, invulnerability and sync waits. Use existing managed callbacks or one-shot deadlines; recover only the owned handoff, then defer/pause after exhaustion.

**Verification:** Source-confirmed missing recovery condition, not a live failure reproduction. The current stopped-run snapshot cannot be used as evidence that combat recovery failed.

### F03 · P2 · A missing native rank reply can remain suppressed indefinitely

**Trigger:** The first achievement request is queued and sent, but no valid reply arrives, or the reply is rejected as malformed.

**Impact:** The requested-ID set retains the ID, so subsequent Request calls do not enqueue another request. With no completion invalidation, character reset or reload, the zone can keep showing unknown rank or an old saved value. The native hook remains active but there is no outstanding-request deadline.

**Source:**
- [Services/FarmingRankProgress.cs:70](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Services/FarmingRankProgress.cs:70)
- [Services/FarmingRankProgress.cs:106](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Services/FarmingRankProgress.cs:106)
- [Windows/MainWindow.ZoneRank.cs:31](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.ZoneRank.cs:31)
- Reference: [AutoFateGrind.Core.Game.SharedFates/SharedFateProgress.cs:320](C:/Users/kama7/Documents/Codex/2026-11-25/files-pasted-by-the-user-ifate/work/autofate-comparison/installed-2.25.0.0/AutoFateGrind.Core.Game.SharedFates/SharedFateProgress.cs:320)

**Comparison:** AutoFateGrind permits repeated explicit requests after a 10-second per-request throttle and separately schedules a forced refresh three seconds after completion. Its implementation is not polling-free and should not be copied wholesale.

**Recommended repair:** Track request completion and one-shot timeout tickets per character and achievement, with a small bounded retry budget and cancellation on logout/disposal. Report timeout explicitly; retain stale saved pace with a freshness label.

**Verification:** Source-confirmed lost-reply path. Native response loss was not deliberately induced in the running game.

### F04 · P2 · Rejected damage/Forlorn strategy writes are cached as applied

**Trigger:** The private BossMod session exists and its strategy API is available, but one or more AddTransientStrategy calls return false for a transient rejection or unsupported track.

**Impact:** Only successful writes enter the owned-strategy list, yet the full desired strategy key is cached unconditionally. The same state skips future attempts. Forlorn targeting or damage policy can therefore be only partially applied without an explicit degraded-state result.

**Source:**
- [Windows/MainWindow.ForlornPriority.cs:57](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.ForlornPriority.cs:57)
- [Windows/MainWindow.ForlornPriority.cs:61](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.ForlornPriority.cs:61)
- [Windows/MainWindow.ForlornPriority.cs:66](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.ForlornPriority.cs:66)
- [Windows/MainWindow.FarmingBossMod.cs:55](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.FarmingBossMod.cs:55)

**Comparison:** The reference has owned combat-control paths, but no identical transient-write failure behavior is asserted. iFate itself already uses a stronger success-aggregated retry pattern in TickFarmingStrategies.

**Recommended repair:** Separate unsupported capabilities from transient failures. Cache acknowledged writes, retry recoverable rejections with a finite deadline, expose degraded Forlorn/damage status, and keep ownership cleanup for every accepted write.

**Verification:** Source-confirmed false-return path. Add a fault-injected IPC regression that rejects one write and later accepts it without changing the desired state.

### F05 · P2 · Generic event-object fallback accepts an explicitly different FATE ID

**Trigger:** While the FATE is running, a targetable event-like object with a nonzero different FATE ID sits within the 18-metre objective fallback radius and within the selected FATE bounds.

**Impact:** The mismatch check allows this object through as long as it is event-like and close. A known foreign event can be targeted/interacted with rather than rejected. The native starter/objective resolvers are stricter; the generic fallback weakens that association.

**Source:**
- [Windows/MainWindow.NpcFateActions.cs:142](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.NpcFateActions.cs:142)
- [Windows/MainWindow.NpcFateActions.cs:145](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.NpcFateActions.cs:145)

**Comparison:** AutoFateGrind starter and collection flows resolve the native MotivationNpc/ObjectiveNpc. iFate does this too, but retains a broader generic world-object path.

**Recommended repair:** Reject a nonzero foreign FATE ID unconditionally. Restrict zero-ID fallbacks to an explicit objective/starter identity or verified module rule, and check dialogue ownership before accepting prompts.

**Verification:** Source-confirmed predicate counterexample; no foreign NPC was interacted with during the audit.

### F06 · P2 · Native gold reward is acknowledged before its consumer succeeds

**Trigger:** RecordNativeFateReward throws during lookup, completion handling or persistence after the reward has passed the duplicate gate.

**Impact:** The observer removes the queued reward and marks it seen before invoking the consumer. It logs a consumer exception but neither requeues nor rolls back the duplicate acknowledgement; subsequent addon notifications are suppressed for 60 seconds. Authoritative rank may later refresh, but session/history credit and durable recording are not guaranteed by this delivery path.

**Source:**
- [Services/FateRewardObserver.cs:55](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Services/FateRewardObserver.cs:55)
- [Services/FateRewardObserver.cs:57](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Services/FateRewardObserver.cs:57)
- [Windows/MainWindow.NativeFateReward.cs:35](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/Windows/MainWindow.NativeFateReward.cs:35)
- [iFate.Core/Services/NativeFateRewardGate.cs:13](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/iFate.Core/Services/NativeFateRewardGate.cs:13)

**Comparison:** No equivalent failure-injected durability guarantee is established for AutoFateGrind. This is an iFate reliability defect independently of parity. Existing transactional campaign credit does not make this observer acknowledgement transactional.

**Recommended repair:** Use an idempotent pending/committed reward receipt and acknowledge only after successful application. Preserve failed deliveries for bounded retry/review without replaying inventory actions or double-counting session credit.

**Verification:** Source-confirmed exception path. Existing reward tests cover medal filtering and deduplication, not consumer-failure redelivery.

### F07 · P3 · Error-log file rotation has no aggregate retention limit

**Trigger:** Repeated errors continue over days or produce many 32-MB log parts.

**Impact:** The queue and individual file size are bounded, but total retained disk usage grows without a configured age/byte/file cap. This is retained maintenance debt rather than evidence of a current game crash.

**Source:**
- [iFate.Core/Services/RuntimeFaultRecorder.cs:93](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/iFate.Core/Services/RuntimeFaultRecorder.cs:93)
- [iFate.Core/Services/RuntimeFaultRecorder.cs:101](C:/xampp/ProjectX/ffxiv-dalamud-plugin/iFate/iFate.Core/Services/RuntimeFaultRecorder.cs:101)

**Comparison:** No aggregate retention parity claim is made for the reference. iFate should meet its own long-running diagnostics budget.

**Recommended repair:** Prune closed log parts by a documented total-byte/age budget on the background writer, preserving the active part and a recent crash window.

**Verification:** Source-confirmed absence of pruning in the recorder. No user logs were deleted.

## Feature comparison

The earlier major missing feature groups now have independent implementations: profiles/character binding, party guards, inventory maintenance, grouped exclusions, Viper controls, temporary maps, duty return, breaks and empty-zone switching. Remaining differences are mostly failure handling, provider capabilities and live validation, rather than a list of wholly absent UI switches.

### Combat provider selection — Independent

iFate: Standard BossMod and RSR; encounter-scoped recovery override preserves saved selection.

AutoFateGrind: Reference integrates its edition-specific BossMod controls/preset.

Difference/limit: BossModReborn deliberately excluded. Old enum names remain for saved configuration compatibility.

Source: `Windows/MainWindow.CombatEngine.cs; Services/BossModIpcClient.cs`.

### Provider recovery — Partial

iFate: Unavailable/rejected activation, missing rotation, wrong job, lost Auto and dispatch exceptions; bounded retry/switch/pause.

AutoFateGrind: Progress-based preset bounce and specified engagement abandonment.

Difference/limit: Silent progress failures remain: F02.

Source: `Windows/MainWindow.CombatRecovery.cs; iFate.Core/Services/CombatRecoveryState.cs`.

### Current job rotation — Independent

iFate: RSR checks current job readiness; BossMod preset includes 21 combat jobs.

AutoFateGrind: Reference bundled combat preset and owned control policy.

Difference/limit: Action availability/level, cooldowns and user-disabled skills remain provider decisions; no all-job live action certification.

Source: `Windows/MainWindow.RotationSolver.cs; iFate.Core/Services/IFateBossModPreset.cs`.

### Selected-FATE target range — Implemented

iFate: Loaded eligible selected-FATE enemies have no configured search-radius cap.

AutoFateGrind: Reference exposes pull reach/count policies.

Difference/limit: Client object loading is the real detection limit; not unlimited visibility across the zone.

Source: `Windows/MainWindow.CombatRadar.cs`.

### Retaliation — Implemented

iFate: Targets/cast targets attacking the player enter the radar and are retained by retaliation tracking.

AutoFateGrind: Reference clears blocking combat and controls engagement.

Difference/limit: No live kill-back guarantee; targetability and loaded objects still apply.

Source: `Windows/MainWindow.CombatRadar.cs`.

### Forlorn priority — Partial

iFate: BNpcName 6737/6738; target lock before collection, tank gathering suspended.

AutoFateGrind: Reference prioritizes special FATE enemies through its engagement logic.

Difference/limit: Private BossMod targeting requires acknowledged strategy support; F04 and shared-channel capability limits apply.

Source: `Windows/MainWindow.ForlornPriority.cs; iFate.Core/Services/CombatPriorityPolicy.cs`.

### Tank gather and AoE — Implemented

iFate: Gather/burn phases, survival thresholds, progress cutoff and optional range/count caps.

AutoFateGrind: Reference pull settings, limits and progress cutoff.

Difference/limit: Default iFate range/count uncapped by user preference; optional controls now exist.

Source: `iFate.Core/Services/TankGatheringController.cs; Windows/MainWindow.CombatRadar.cs`.

### Clear-speed policy — Partial

iFate: Target-life trend, gathering-aware burst and private BossMod AoE/buff policies.

AutoFateGrind: Reference owned combat controls and bundled preset.

Difference/limit: No measured DPS or clear-time gain; rejected writes can be cached, F04.

Source: `iFate.Core/Services/JobCombatPlanner.cs; Windows/MainWindow.ForlornPriority.cs`.

### Viper gap close — Implemented

iFate: Optional minimum-distance policy, maximum 20m, blocked during hazards/dodges; owned standard BossMod strategy.

AutoFateGrind: Reference version-specific Viper control.

Difference/limit: RSR keeps its own movement skill decisions; no Reborn integration.

Source: `Windows/MainWindow.ViperDashStrategy.cs`.

### Bundled combat preset — Implemented

iFate: Independent 21-job preset, explicit install/select; private per-session clone.

AutoFateGrind: Reference bundled preset revision.

Difference/limit: No settings or preset import; custom modules may not expose every tuning track.

Source: `iFate.Core/Services/IFateBossModPreset.cs; Windows/MainWindow.BossModPresetPackage.cs`.

### Sideways dodge clearance — Partial

iFate: Lateral destinations with random 1–3m clearance committed per detected cast, validated against known hazards.

AutoFateGrind: BossMod movement/hazard behavior depends on reference provider/modules.

Difference/limit: Only recognized loaded hostile cast geometries are modeled; cannot claim all attacks, persistent fields or unavoidable damage are dodged.

Source: `Windows/MainWindow.CombatSidestep.cs; Windows/MainWindow.CombatHazards.cs`.

### Landing recovery — Implemented

iFate: Alternative landing after five seconds without movement; finite eight-attempt budget.

AutoFateGrind: Reference navigation uses its MoveOp/stuck detector architecture.

Difference/limit: Different movement implementation; no live difficult-terrain equivalence test.

Source: `iFate.Core/Services/LandingRecoveryPolicy.cs`.

### Starter NPC identity and range — Partial

iFate: Native MotivationNpc, EventFramework.CheckInteractRange and InteractWithObject return value.

AutoFateGrind: Same native identity/range/interaction contracts via clib.

Difference/limit: Range fix aligns; approach timeout does not, F01. Generic event identity fallback remains broad, F05.

Source: `Windows/MainWindow.NpcInteractionTransport.cs; Windows/MainWindow.NpcFateActions.cs`.

### Target/readiness/opening waits — Implemented

iFate: 500ms target confirmation, readiness budget, 2.5s accepted-opening wait, rejection backoff, three attempts.

AutoFateGrind: Reference target/readiness/opening waits and bounded attempts.

Difference/limit: Not an exact end-to-end equivalent because movement, cancellation and retry ownership differ.

Source: `iFate.Core/Services/NpcInteractionGate.cs`.

### Starter dialogue choices — Partial

iFate: Owned dialogue first choice, yes/no and Talk via TextAdvance scope.

AutoFateGrind: Reference NpcInteraction dialogue driver.

Difference/limit: Needs a successful starter-to-running live sequence after 1.8.3.

Source: `Services/FateAutomationService.cs`.

### TextAdvance dependency — Implemented

iFate: External scope with Talk skip, request fill and hand-over readiness verification.

AutoFateGrind: External-control options for Talk/Request.

Difference/limit: iFate fails closed on unknown readiness; an unarmed status is not proof of enabled in-game dialogue support.

Source: `Services/TextAdvanceIpcClient.cs`.

### Collection gathering and hand-in — Implemented

iFate: Native ObjectiveNpc and key items, batch/urgent leftovers, 40s approach and 20s dialogue budgets.

AutoFateGrind: Reference collection flow with equivalent major budgets.

Difference/limit: Strict receipts and dialogue ownership differ; successful live full flow remains unverified.

Source: `Windows/MainWindow.FarmingCollection.cs; Windows/MainWindow.CollectionDialogue.cs`.

### Collection Request completion — Independent

iFate: TA grace then native single-slot fill/registered hand-over; requires inventory decrease and dialogue closure.

AutoFateGrind: Reference Request hand-over and manual fill fallback.

Difference/limit: Accepted-but-uncertain outcome pauses for review rather than claiming success.

Source: `Windows/MainWindow.CollectionDialogue.cs; iFate.Core/Services/CollectionHandInDialogue.cs`.

### Collection BossMod fallback — Implemented

iFate: Optional once per encounter, 60-second budget, held >=10, no accepted/open dialogue, private helper strategy.

AutoFateGrind: Reference can rely on owned BossMod FATE helper controls.

Difference/limit: Requires standard shared strategy APIs and private clone; disabled under ambiguous Reborn channels.

Source: `Windows/MainWindow.CollectionBossModFallback.cs`.

### Gemstone shopping list — Implemented

iFate: Independent prioritized orders, named selected items, archive/restore, vendor choice and receipts.

AutoFateGrind: Reference trade list, archive and trade plans.

Difference/limit: No AutoFateGrind settings import; catalog/vendor/transaction implementations differ.

Source: `Windows/MainWindow.FarmingVendors.cs; Windows/MainWindow.FarmingSupplies.cs`.

### Gemstone cap and return — Independent

iFate: At 1500 blocks new FATEs, shops from selected usable orders, returns to farming zone.

AutoFateGrind: Threshold/cap trade triggers and after-trade options.

Difference/limit: Mandatory cap guard; impossible/unconfirmed shopping pauses instead of ignoring cap.

Source: `Windows/MainWindow.ContinuousFates.cs; Windows/MainWindow.FarmingVendors.cs`.

### Empty-zone switching — Implemented

iFate: Selected-zone order, 0–300s wait, party/Twist guards, bounded failed teleport attempts.

AutoFateGrind: Swap-on-empty with pacing and zone advancement.

Difference/limit: Different navigation/world/instance architecture; complete rotation not live-verified.

Source: `Windows/MainWindow.FarmingRun.cs`.

### Instance/world rotation — Independent

iFate: Existing integration-owned travel with visited/exhausted tracking.

AutoFateGrind: Reference travel/controller policy.

Difference/limit: Dependent on navigation/travel plugin readiness and unlocked destinations.

Source: `Windows/MainWindow.FarmingSelection.cs`.

### Breaks and saved spots — Implemented

iFate: FATE-count schedule, random duration, idle/wander/saved spot, avoid repeated saved spot.

AutoFateGrind: HumanizeBreaks and BreakPlan.

Difference/limit: Independent clock/return ownership; schedule opt-in remains off by default.

Source: `Windows/MainWindow.FarmingBreaks.cs; iFate.Core/Services/FarmingBreakClock.cs`.

### Manual break and early return — Implemented

iFate: Request after current FATE, cancel pending request, finish break and return.

AutoFateGrind: Reference break control workflow.

Difference/limit: No full travel-and-return live validation.

Source: `Windows/MainWindow.FarmingBreaks.cs`.

### Party and queue guards — Implemented

iFate: Duty-ready addon events, party territory mismatch/unknown pause, keep-party-zone and target preference.

AutoFateGrind: Reference party/duty guards.

Difference/limit: Forlorn/attackers/gathering outrank ordinary party target preference.

Source: `Windows/MainWindow.FarmingProfilesAndGuards.cs; Windows/MainWindow.CombatRadar.cs`.

### Duty return — Implemented

iFate: Optional duty-owned ticket, five-second one-shot settle, manual stop/pause/logout cancellation.

AutoFateGrind: Automatic resume for content-owned pauses.

Difference/limit: Safety failures leave run paused; no arbitrary forced resume.

Source: `Windows/MainWindow.DutyReturn.cs`.

### Profiles and character binding — Implemented

iFate: Independent named plans and idle login application; recovery/maintenance opt-ins preserved.

AutoFateGrind: GrindProfiles, CharacterProfiles and automatic application.

Difference/limit: Applying a profile does not start farming or import reference settings.

Source: `Services/FarmingPlanProfiles.cs; Windows/MainWindow.FarmingProfilesAndGuards.cs`.

### Objective type exclusions — Implemented

iFate: Global plus expansion and territory groups.

AutoFateGrind: Context-grouped type exclusions.

Difference/limit: Independent schema, not dictionary import.

Source: `Windows/MainWindow.FateTypeBlacklistGroups.cs`.

### Untouched bonus deferral — Implemented

iFate: Defers only untouched 0% bonus FATEs; fallback if no other candidate.

AutoFateGrind: Fresh bonus deferral policy.

Difference/limit: Earlier overbroad filter is corrected; live parity not certified.

Source: `iFate.Core/Services/FarmingComparisonPolicies.cs`.

### Temporary obstacle maps — Implemented

iFate: Optional standard BossMod map <=80m, async completion observation, quality checks/session blacklist.

AutoFateGrind: Runtime obstacle-map generation and bad-map tracking.

Difference/limit: Off by default; provider generation can still cost framework time. No polling-free/zero-lag inference.

Source: `Windows/MainWindow.FateObstacleMaps.cs`.

### Companion support — Implemented

iFate: Summon/greens, owned companion stance selector, rank-cap onion opt-in with strict receipt.

AutoFateGrind: Companion and onion maintenance features.

Difference/limit: Onion feeding is separate from ordinary greens/stance; native maintenance contract pinned.

Source: `Windows/MainWindow.ChocoboCompanion.cs; Windows/MainWindow.InventoryMaintenance.cs`.

### Materia extraction — Implemented

iFate: Equipped 100%-spiritbond extraction, per-run budget, persisted intent, identity and exact inventory receipt.

AutoFateGrind: Reference between-FATE extraction maintenance.

Difference/limit: Off by default; interrupted native action holds for manual review.

Source: `Windows/MainWindow.InventoryMaintenance.cs; iFate.Core/Services/InventoryMaintenancePolicy.cs`.

### Gold clear detection — Partial

iFate: Managed FateReward addon scalar receipt, medal filtering, duplicate gate, session/history reconciliation.

AutoFateGrind: Reference completion and SharedFateProgress refresh.

Difference/limit: Consumer failure is acknowledged early, F06. No fresh successful gold-clear live test this audit.

Source: `Services/FateRewardObserver.cs; Windows/MainWindow.NativeFateReward.cs`.

### Zone rank and ETA persistence — Partial

iFate: Native achievement hook, saved character/zone progress and rolling pace, current-zone main/HUD display.

AutoFateGrind: Native SharedFateProgress with throttled explicit requests and completion refresh.

Difference/limit: Missing-reply retry gap F03; ETA is an estimate, not a guaranteed countdown.

Source: `Services/FarmingRankProgress.cs; Windows/MainWindow.ZoneRank.cs`.

### Unified main UI and zones — Implemented

iFate: One main workspace with Zones, Shopping, Run plan, live tracker, Plugins and retained notes.

AutoFateGrind: Reference farming pages/popouts.

Difference/limit: Dormant legacy rendering code remains; no separate new farming window restored.

Source: `Windows/MainWindow.Workspace.cs`.

### Compact HUD — Implemented

iFate: Start/Resume/Stop, job level/XP, current-zone rank/ETA, compact FATE rows and tooltips.

AutoFateGrind: Reference live popout.

Difference/limit: Viewport/font scaling and scroll fallback exist; visual fit not inspected through UI.

Source: `Windows/FateHudOverlay.cs; Windows/MainWindow.QuickView.cs`.

### Transparency and collapse — Implemented

iFate: Idle alpha .1; hover/activity opaque; collapsed window remains opaque.

AutoFateGrind: Reference presentation differs.

Difference/limit: Main chrome pushes before idle alpha, preserving the requested opacity rule.

Source: `Windows/MainWindow.IdleTransparency.cs; Windows/MainWindow.FarmingAppearance.cs`.

### Resizable layout — Partial

iFate: Responsive sidebar/page selector, columns/map stacking/wrapped controls and vertical scrolling.

AutoFateGrind: Reference layout differs.

Difference/limit: No visual certification for every page, font size, DPI or localized label.

Source: `Windows/MainWindow.ResponsiveLayout.cs; Windows/MainWindow.Workspace.cs`.

### Installer and icon — Partial

iFate: Self-contained Windows x64 normal-folder installer, embedded verified package and repository icon.

AutoFateGrind: Reference distribution through its repository.

Difference/limit: Existing live bridge supports upgrade; first install during running game still requires Dalamud repository setup. Separate-PC execution not verified.

Source: `installer/Program.cs; iFate.Core/Services/InstallerPayload.cs`.

### Polling/performance requirement — Partial

iFate: Event-driven rewards/plugin changes/inventory/CLI signals and one-shot duty return; managed frame/timed decision checks remain.

AutoFateGrind: Reference uses task/tick loops, timers and explicit refresh throttles.

Difference/limit: iFate is not literally without polling. 100ms dodge, 250ms radar/RSR decisions and 1s run/cache checks exist; no CPU/lag benchmark performed.

Source: `Windows/MainWindow.Performance.cs; Windows/MainWindow.CombatRadar.cs`.

### Localization and notes — Partial

iFate: Retained release history and multiple farming-control languages.

AutoFateGrind: Reference localization/changelog policy.

Difference/limit: Dynamic diagnostics remain partly English; translation completeness and reference acknowledgement UI differ.

Source: `CHANGELOG.md; Windows/MainWindow.Workspace.cs`.

## Important requirement and capability limits

- **Not literally polling-free.** Managed frame callbacks still perform throttled game-state reads: radar/RSR decisions at 250ms, sidestep decisions at 100ms and managed-run/cache checks at roughly one second. Reward, inventory, plugin-change and CLI delivery use events/signals; duty return uses a one-shot callback. No new repeating timer was introduced in these updates, but that is a narrower claim. AutoFateGrind also uses tick/task loops. No performance trace proves lower lag.
- **Standard BossMod with Reborn present:** the verified /vbm command transport can still select/clear standard presets. Shared BossMod.* channels are intentionally blocked if Reborn is loaded, so private preset cloning, transient strategies, collection fallback and maps can be unavailable while basic BossMod is available. This guard must remain; expose separate capabilities rather than sending ambiguous IPC. No new claim about which forks are currently loaded is made from historical logs.
- **Native hook safety:** the achievement delegate is rooted before installation, original handler is called once, replies are marshalled to the framework, and detachment retains the root if it fails. These protections do not prove ABI safety or crash freedom after a game patch. Managed catch blocks do not make invalid native pointers safe. No new native stress test was run.
- **Dodge coverage:** lateral clearance policy is present, but only the modeled hostile casts enter its hazard field. Instant/persistent/special mechanics and unavoidable attacks are not universally covered; a safe path may not exist. Per-cast randomness is stable during replans and resampled for a new detected cast.
- **All job skills:** RSR/BossMod decide legal skills at the current level and respect their disabled-action lists. Do not equate a job-ready status or 21-job preset schema with using every skill or optimal measured damage.
- **Installer portability:** Windows x64/XIVLauncher/Dalamud are prerequisites. Paths derive from user environment, with custom-root flags. Verified existing-bridge upgrades are different from first-time installation while the game is running; that first setup still asks for repository installation in Dalamud. Same-version mismatched files are refused for live repair. No second physical PC was tested.
- **UI/localization:** responsive layout, compact overlay, zones, XP/rank lines, opacity and collapse rules exist. CLI diagnostics cannot certify visual clipping/DPI/font behavior. Dynamic text remains partly English.

## Verification performed

- Release/x64 solution build, warnings as errors and Dalamud packaging: passed, zero ordinary warnings/errors.
- Offline tests: 406 Core + 220 plugin/contract = 626 passed; zero failed or skipped. These are not real in-game rotation/NPC/vendor tests.
- Runtime test-coupling guard and normal plugin package smoke check: passed.
- Existing self-contained installer --verify-package: passed; embedded archive 935,090 bytes, SHA256 2CFB9B598965825A7FB2CCFD8750CE6C6BC73DA6CB2A55C30C06B622BCB3E17D. This validates package integrity, not the complete live install on another PC.
- Roslyn all-source syntax traversal: zero parse errors, 74 review candidates (68 empty catches, one native callback boundary, five potential blocking calls). Candidate counts are triage signals, not confirmed bug counts.
- Extended .NET analyzer rebuild: 1,066 warnings, zero errors. Parsed file/line ledger has 1,060 rows. Leading categories include broad catches, naming/style, static candidates and public null guards. Delegated cleanup produces ownership false positives; non-security movement RNG is intentional. Remaining CTS/stream-construction/retention debt is not erased by the ordinary clean build.
- JSON/XML/PowerShell syntax: 35 files parsed, zero failures. Four workflow definitions were reviewed; no hosted GitHub Actions job was executed. Existing Linux Core / Windows plugin separation and offline-contract labeling remain.
- NuGet.org advisory query: succeeded, no vulnerable resolved packages reported. Configured Dalamud feed failed DNS resolution; native/game/plugin DLLs are outside this advisory result. Outdated query shows ProtectedData 10.0.15 -> 11.0.0; no blind major upgrade made.
- Correlated read-only live bridge: one normal iFate 1.8.3 copy loaded; managed farming stopped, no selected FATE; MCH 83 in zone 818, current zone native rank maxed. No current attack/hand-in success can be inferred from this idle automation state.

## Repair order and acceptance checks

1. Fix F01 and F02 together: bound starter approach/replans and prove recovery from a provider that remains enabled while engagement stalls. Avoid interrupting actual gathering, dialogue or invulnerability waits.
2. Fix F03/F06: bounded event-triggered rank retries and idempotent gold receipt delivery across consumer/persistence failures. Prove progress survives reload and no duplicated clear is credited.
3. Fix F04/F05: retry only recoverable strategy rejections, display unsupported capabilities, and reject known foreign objective identities.
4. Add the log budget, then perform controlled in-game starter -> Talk/choice -> running -> collect -> Request -> inventory decrease -> dialogue closed -> reward -> persisted rank/ETA verification. Separately validate retaliation, Forlorn, provider handoff, dodge movement, zone/break return and shopping receipts.

## Evidence and retention

The versioned outputs retain the full findings, 139-setting reconciliation, workflow matrix, source hashes/coverage, syntax/analyzer results, build/test/package/dependency logs and read-only live snapshot. Existing release notes and previous audit reports remain unchanged. No release version was bumped for documentation-only audit work.
