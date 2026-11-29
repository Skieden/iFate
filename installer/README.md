iFate portable installer 1.7.29

Requirements
Windows x64 with XIVLauncher and Dalamud API 15 already installed and configured. The executable includes its .NET runtime; no separate SDK/runtime installation or administrator access is required. This installer does not install XIVLauncher or Dalamud itself. Install the combat/navigation plugins listed on iFate's Plugins page for the features you select.

First installation (automatic)
Close FFXIV, run Install-iFate.exe, then start FFXIV through XIVLauncher with Dalamud enabled. The installer writes normal installed plugin files, registers its local repository and backs up Dalamud configuration before changing it. Start/configure iFate in game; a clean installation does not start farming automatically.

Update while the game is running
If a compatible iFate install bridge is already loaded, run Install-iFate.exe. Dalamud unloads the previous copy and installs/loads the new normal copy. Settings and the plugin profile identity are retained. A previously running FATE run is restarted after the handoff. Success is checked against the loaded version, path and exactly one normal loaded copy.

First installation while the game is running and no iFate is loaded
Run Install-iFate.exe. It starts the local repository helper and displays this repository URL:
http://127.0.0.1:45973/pluginmaster.json
Add the URL to Dalamud's custom repositories in settings, save, then install iFate through Dalamud's plugin installer. The executable reports setup pending (exit code 2), rather than claiming iFate has loaded. Alternatively, close the game and rerun the executable for automatic installation. The helper stays available after the installer window closes.

Default locations (resolved separately on each PC)
%APPDATA%\XIVLauncher\installedPlugins\iFate\<version>\
%APPDATA%\XIVLauncher\dalamudConfig.json
%LOCALAPPDATA%\iFateInstaller\<version>\
No developer checkout, original user's account name or devPlugins installation is required.

Custom/portable XIVLauncher paths
Install-iFate.exe --xl-root "D:\XIVLauncher data"
Optional: --plugin-dir "D:\Dalamud normal plugins" --config "D:\XIVLauncher data\dalamudConfig.json"
Select the actual configuration and plugin locations used by that Dalamud installation. Live upgrades use the running Dalamud host's own plugin directory. --xl-root also selects the bridge's pluginConfigs directory.

Other options
--help: show installation modes and path options.
--verify-package: validate the embedded archive, identity, required files, API level and version without installing.
--serve: repository helper mode; normally launched automatically.

Results and helper
%LOCALAPPDATA%\iFateInstaller\last-install.json records a completed installation. Offline installation reports Loaded=false and RequiresGameStart=true. Live installation reports its normal loaded version/path.
The repository listens only on this PC at 127.0.0.1:45973 and serves the packaged manifest, ZIP and icon. No Windows startup entry, scheduled task or system service is added. Keep the helper and repository association; the normal plugin starts its helper as needed. Future package updates are distributed as a new installer, rather than downloaded from a public update server.

Validation
440 automated tests passed. Tested an actual package in an isolated clean configuration and custom plugin directory with spaces, retaining unrelated settings, disabling the legacy iFate dev load location and verifying the installed DLL assembly/version. Tested the executable's first-time-live setup branch against an isolated configuration, with setup-pending exit code 2. Live-upgraded the running installation to 1.7.19.0 and confirmed one normal copy. A separate physical PC was not available for testing.

Online references
https://dalamud.dev/plugin-publishing/custom-repositories/
https://dalamud.dev/plugin-development/plugin-metadata/
https://github.com/goatcorp/Dalamud/blob/master/Dalamud/Plugin/Internal/PluginManager.cs
https://github.com/goatcorp/Dalamud/blob/master/Dalamud/Plugin/Internal/Types/Manifest/LocalPluginManifest.cs

Combat note
1.7.19 shares lateral dodging across live FATE combat and surviving-attacker retaliation, with a fresh random 1-3 metre clearance beyond detected attack edges for each new dodge. Overlapping hazards, player hitbox and viable floor points are checked. Unavoidable targeted hits, missing attack geometry, missing navigation or no safe lateral point cannot be guaranteed dodgeable.
1.7.20 repeat-install fix: rerunning an identical installed version verifies package files and returns already installed without unloading or replacing its folder. A same-version package with changed files is rejected; changed releases require a higher version. Verified two consecutive reruns against the loaded 1.7.20.0 installation, retaining one copy and the active run.

TextAdvance is required for starting automation in 1.7.24. Install/enable it from https://github.com/NightmareXIV/MyDalamudPlugins/raw/main/pluginmaster.json . iFate uses its own external-control scope for NPC dialogue, request filling and hand-over; controls are released on stop, pause, completion, zone change, logout or unload. A live IPC request was accepted and successfully released; 454 automated tests passed. The full hand-in still requires a live collection-FATE validation.

1.7.27 dialogue correction: visible addon checks, scope retention through open NPC dialogue, vendor conversation support, documented readiness checks and blocking-plugin diagnostics. TextAdvance was globally disabled on this PC and was enabled via its documented /at enable command. Live readback confirms enabled=true, paused=false and talk-skip=true before, during and after the iFate IPC control check. 466 tests passed. The user then reopened the NPC conversation and confirmed dialogue now advances.

1.7.29 corrects the recorded gemstone confirmation whose text did not include the item name. It confirms only the fresh owned purchase with matching native shop currency/item/cost and wallet, and still requires inventory and currency changes for success. The native button helper now uses its registered component event. 475 tests passed; 1.7.29.0 was installed and loaded in the running game. A fresh live gemstone purchase has not yet been observed.

1.8.6 build correction: build the plugin and installer with the same configuration/platform. The default x64 Release package is `bin/x64/Release/iFate/latest.zip`. The installer now derives this path from the build properties and verifies its embedded manifest version before building. `PluginPackagePath` can explicitly select an already built package; a version mismatch fails the build. The package smoke check verifies DLL/manifest versions and compares packaged payload hashes with the build output.

The persistent repository helper uses separate standard I/O handles so CLI installation exits cleanly while the helper remains available. An updated helper is stopped before its executable is replaced; rerunning a corrected installer does not try to overwrite the running Windows executable.
