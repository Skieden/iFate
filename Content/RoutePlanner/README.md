# Route Planner — Integration & Migration Notes

Overview
- The Route Planner prototype has been integrated into the iFate plugin UI. The planner is available as a top-level "Route Planner" tab and a compact Control Panel mini-widget with a popup.

Migration Notes
- A new configuration property was added: `PlannerCurrentZoneId` in `Configuration.cs`. The planner syncs the selected zone into this property for automation and persistence.
- Prototype data (development-only) has been archived and removed from the active content folder. If you want to re-enable the prototype data, copy the archived JSON files back into `Content/RoutePlanner/prototype/`.

Archived prototype files
- artifacts/archive/RoutePlanner-prototype-2026-04-14/zones-dt.json
- artifacts/archive/RoutePlanner-prototype-2026-04-14/fates-dt.json

Developer notes
- Main integration entry: `Windows/MainWindow.RoutePlanner.cs` (UI and loading logic).
- Model definitions: `Content/RoutePlanner/Models.cs`.
- Prototype HTML (kept in-place): `Content/RoutePlanner/index.html` (development reference only).

How to restore prototype data
1. Create the `Content/RoutePlanner/prototype/` folder if missing.
2. Copy the archived files from `artifacts/archive/RoutePlanner-prototype-2026-04-14/` into it.
3. Rebuild and restart the plugin; the planner will auto-load the prototype JSON when present.

Change log
- 2026-04-14: Archived prototype JSON files and added this README.
