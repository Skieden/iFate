Map fallback assets

Place optional map texture image files here to provide bundled fallbacks when in-game map textures are unavailable.

Naming convention
- Files should be named as `{territoryTypeRowId}_{mapId}.png` or `{territoryTypeRowId}_{mapId}.jpg` (example: `156_25.png`).
- `territoryTypeRowId` is the TerritoryType row id, and `mapId` is the Map row id.

Usage
- The plugin will look in this folder for fallback images at runtime. If a fallback image exists for a requested map, the plugin will use it as a fallback source for map previews.
- Start by dropping optimized PNGs (reasonable max dimensions, power-of-two sizes recommended) into this folder.

Next steps (will be implemented after you confirm)
- Add runtime loader that converts these image files into Dalamud textures and registers them in the plugin's preview cache so they render in the UI.
- Optionally embed map assets as manifest resources instead of external files. Current plan: keep external files in `Content/MapFallbacks` for easier updates without rebuilding the plugin.

If you want me to proceed, I can implement the loader now and wire these assets into the existing `mapPreviewTextureCache` so they appear as real maps in the UI.