# iFate Portability Plan

## Implemented Now

- Added a new Sightings tab and persistent sightings inbox.
- The inbox now merges local tracker observations with live Sonar fate chat relays, preserving map-link-backed remote calls even when the FATE is not locally visible.
- Added a dedicated Planning tab that combines live recommendations, stored sightings, relay-backed map intel, and route actions into one queue and sketch surface.
- Added an explicit automation-stage board so route, teleport, arrival, and interaction state are visible as a single lifecycle instead of being inferred from scattered status strings.

## Product Backlog

1. Improve combat target clarity.
   - Goal: BetterTargetingSystem or EnmityHp-style target ranking, hp visibility, and target reason strings.
2. Expand the content catalog into a search-first planner.
   - Goal: InventoryTools or AllaganItemSearch-style reward lookup, unlock search, and source highlighting.
3. Expand the dossier into a searchable encyclopedia.
   - Goal: BeastieBuddy, Hunty, Collections, and BlueMageHelper-style references for related mobs, chains, achievements, and unlocks.
4. Tighten optional combat handoff policy.
   - Goal: BossModReborn, RotationSolver, and WrathCombo-inspired readiness checks, preset resolution visibility, and clearer handoff state.
5. Add structured notification policy.
   - Goal: OhHey or GoodFriend-style configurable toast and alert routing for high-value windows and nearby boss or bonus FATEs.

## Port Matrix

| Plugin | Portable Idea | iFate Fit | Priority |
| --- | --- | --- | --- |
| AbilityAnts | Cooldown cue styling | Minor polish for route or sync prompts only | Skip |
| AllaganItemSearch | Search-first browsing | Reward and unlock search in Content Catalog | Medium |
| AllaganMarket | Historical listing summaries | Weak fit for FATE-focused workflow | Skip |
| Artisan | Task solver and queue UX | Useful only as inspiration for staged automation and job readiness checks | Low |
| AutoHook | Event-driven automation loop | Fishing-specific, little value outside state-machine patterns | Skip |
| Automaton | Misc tweaks aggregation | No clear iFate port target | Skip |
| AvantGarde | Crowd-sourced hint tables | Could inform collaborative FATE hint catalogs later | Low |
| BeastieBuddy | Searchable mob database | Strong fit for FATE dossier and spawn or family reference | High |
| BetterTargetingSystem | Smarter target ranking | Strong fit for FATE combat target assist | High |
| BisBuddy | Highlight important items in context | Medium fit for content rewards and relic requirements | Low |
| BlueMageHelper | In-context location hints | Medium fit for FATE-specific unlock or mob notes | Medium |
| BossMod | Combat module visibility | Useful only where it overlaps current optional handoff | Medium |
| BossModReborn | Preset and combat handoff clarity | Already integrated, keep expanding the handoff layer | High |
| BozjaBuddy | Specialized activity planner | Limited direct fit, mostly pattern inspiration | Low |
| CharacterPanelRefined | Surface only useful stats | Moderate fit for route and combat readiness summaries | Low |
| ChatTwo | Better chat filtering and tabs | Strong fit for relay inbox, share history, and sighting log review | High |
| ChilledLeves | Navmesh-assisted step execution | Strong fit for a more explicit automation state machine | Medium |
| ClarityInChaos | Auto-adjust presentation | Limited fit outside optional UI simplification | Skip |
| Collections | Searchable completion encyclopedia | Strong fit for FATE, mount, relic, and Shared FATE tracking | High |
| Congratulations | Lightweight event notification | Minimal fit beyond optional celebratory toasts | Skip |
| Craftimizer | Simulation and assistant UX | Useful for planner-style UI patterns, not core feature parity | Low |
| CurrencySpender | Currency usage discovery | Good fit for explaining FATE reward spending value | Medium |
| Dalamud.FindAnything | Command palette and global search | Strong fit for fast FATE, reward, and zone lookup | Medium |
| EnmityHp | Enemy health visibility | Strong fit for combat FATE target triage | High |
| EurekaHelper | Zone-specific tracker patterns | Good inspiration for activity-specific zone overlays | Low |
| ExplorersIcebox | Route-assisted grinding workflow | Medium fit for farm-lane batching and hands-off travel loops | Low |
| GatherbuddyReborn | Robust travel and automation loops | Strong fit for route, teleport, and action-state orchestration | High |
| GoodFriend | Event notification management | Useful pattern for configurable high-value FATE alerts | Low |
| HighFpsPhysicsPlugin | Runtime guardrail mindset | Not a product feature for iFate | Skip |
| Hunty | Searchable hunt log with location actions | Strong fit for a better FATE or mob dossier | High |
| ICE | Automation hub with plugin interoperability | Strong fit for staged travel and helper orchestration patterns | Medium |
| InventoryTools | Search, highlighting, and source lookup | Strong fit for catalog, rewards, and relic planning | High |
| IslandWorkshopSearch | Narrow search pattern | Very limited fit | Skip |
| Lifestream | Faster teleport and shard travel | Already integrated as optional teleport helper | Medium |
| MacroChain | Chainable scripted actions | Low fit, though macro sequencing ideas may help fallback automation | Low |
| MapLinker | Persist and recall map links | Strong fit for shared FATE relay history and inbox actions | High |
| Mappy | Richer interactive map | Strong fit for a dedicated route and FATE planning surface | High |
| MiniMappingway | Minimap presence markers | Good fit for party-aware route support and nearby activity hints | Medium |
| MonsterLootHunter | Material source lookup | Medium fit for reward and zone-value explanation | Medium |
| OhHey | Configurable notifications | Medium fit for bonus or boss FATE alerts | Medium |
| PixelPerfect | Hitbox or radius visualization | Strong fit for FATE radius, interact range, or combat spacing hints | Medium |
| PriceCheck | Fast price-on-hover | Medium fit for reward valuation in the catalog | Medium |
| PriceInsight | Cached market pricing on hover | Medium fit for persistent reward value context | Medium |
| Questionable | Step machine, quest automation, dependency gating | Strongest automation architecture reference for iFate | High |
| QuestMap | Unlock graph and interactive map | Strong fit for progression-aware content catalog and map tab | High |
| RetainerSales | Focused event summaries | Low fit beyond notification style inspiration | Skip |
| RotationSolver | Best-action readiness evaluation | Medium fit as optional combat readiness or advisory layer | Medium |
| SonarPlugin | Hunt and FATE relay feed | Strongest product reference for the new sightings inbox | High |
| Splatoon | Scriptable overlay visuals | Medium fit for tactical sketch or optional zone overlays, but scope risk is high | Low |
| TextAdvance | Dialogue automation and confirm patterns | Medium fit for safer FATE prompt handling | Medium |
| vnavmesh | Automatic movement and obstacle avoidance | Already core to iFate route automation | High |
| WrathCombo | Action condensation and smart context | Medium fit for optional native-combat assist policies | Low |
| ZodiacBuddyReborn | Relic step automation | Medium fit for deeper relic-side FATE task flows | Low |

## Current Recommendation

1. Tighten target scoring and action transparency.
2. Expand the content catalog into a searchable rewards and unlock planner.
3. Expand the dossier into a search-first encyclopedia.
4. Add configurable notification policy for high-value windows.
5. Deepen the planning tab with richer map overlays and route previews.