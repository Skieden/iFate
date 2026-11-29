# Compact FATE helper in iFate

Comparison reference: https://github.com/teechep/FATEhelper (Teechep Bird), reviewed 2026-11-05. This implementation uses iFate data and route services; no FATE Helper source code was copied.

Kept from iFate: priority recommendations, tracked FATEs, map links, level checks, unlocked-aetheryte route planning, navigation readiness checks, shared-FATE/relic progression, combat integrations and Stop behavior.

Added to the existing HUD: compact live-zone list, objective icons, bonus markers, bonus/time/progress/distance/level sorting, countdowns, observed waiting timers for NPC/preparing FATEs, player-relative direction arrows, hand-in counts, gemstone/company-seal totals, Forlorn indicators/notifications, and optional new-FATE-after-quiet notifications.

The main control panel now opens as FATE FIELD DESK with the combined live list and collapsible progression/automation controls. Open it normally with `/ifate`; use Full workspace for the advanced pages. The optional overlay opens with `/ifate helper` and toggles with `/ifate hud`. Settings > General > Compact FATE helper controls visible rows, arrows, currency and alerts. The helper lists all current-zone FATEs independently of the dashboard's priority filters. Clicking a name tracks it and opens its map. Go explicitly starts the existing iFate route; it uses that planner's travel/teleport decision. Stop stops movement and combat through the existing shared stop service.

Waiting timers count time observed since entering a zone, not a server spawn time. Waiting FATEs sort after active countdowns within the same bonus tier. Alerts trigger on observed transitions, not on login/zoning; Forlorn disappearance resets the alert. Live snapshots refresh twice per second, without re-scanning objects or sorting on every render frame. Stale entries are revalidated before map/travel actions. Zone transitions suppress the HUD and native currency reads.

The separate installed FATE Helper plugin is untouched. iFate was disabled in the current Dalamud profile; the tested new build can be enabled normally and opened with `/ifate helper`.
