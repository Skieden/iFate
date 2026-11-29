using iFate.Services;
using System.Text.Json;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly FileRequestSignal cliRequests;
    private void TickCliControl()
    {
        if (!this.cliRequests.Consume()) return;
        var directory = this.pluginInterface.ConfigDirectory.FullName;
        var path = Path.Combine(directory, "control-request.json");
        if (!File.Exists(path)) return;
        var consumed = Path.Combine(directory, "control-request.processed.json");
        File.Move(path, consumed, true);
        if (new FileInfo(consumed).Length > 4096) throw new InvalidOperationException("CLI request exceeds 4 KiB.");
        using var document = JsonDocument.Parse(File.ReadAllText(consumed));
        var id = document.RootElement.GetProperty("Id").GetString();
        var action = document.RootElement.GetProperty("Action").GetString();
        if (string.IsNullOrWhiteSpace(id) || action is not ("start" or "stop" or "pause" or "resume" or "status" or "trace" or "stance" or "bossmod" or "install" or "textadvance-check" or "textadvance-enable" or "npc-continue" or "companion-enable"))
            throw new InvalidOperationException("Unsupported CLI action or missing request Id.");
        // Consume before dispatch: stale request files must never restart a stopped/reloaded plugin.

        if (action == "stop") this.StopEverythingFromUi("Stopped through CLI");
        else if (action == "npc-continue") this.ContinueCurrentFateNpcDialogue();
        else if (action == "companion-enable")
        {
            var companion = this.configuration.ChocoboCompanion;
            companion.Enabled = companion.AutoSummon = companion.AutoResummon = companion.BetweenFates = companion.WhileWaiting = true;
            this.configuration.FarmingRun.SummonChocobo = true;
            this.chocoboCompanion.Reset();
            this.companionSummonRequestedUntil = DateTime.UtcNow.AddSeconds(60);
            this.configuration.Save();
        }
        else if (action == "stance")
        {
            var requested = document.RootElement.GetProperty("Stance").GetString();
            if (!Enum.TryParse<CompanionStance>(requested, true, out var stance) || !Enum.IsDefined(stance))
                throw new InvalidOperationException("Unknown companion stance.");
            this.ApplyCompanionStance(stance);
        }
        else if (action == "install")
        {
            var packagePath = document.RootElement.GetProperty("PackagePath").GetString() ?? "";
            if (!NormalPluginInstaller.IsTrustedPackagePath(packagePath))
                throw new InvalidOperationException("Install requests are only accepted for packages staged by the iFate installer.");
            this.StopEverythingFromUi("Installing iFate update");
            NormalPluginInstaller.Begin(this.pluginInterface, packagePath,
                document.RootElement.GetProperty("Sha256").GetString()!, id!);
        }
        else if (action == "bossmod")
        {
            var bundled = this.bossModIpc.IsAvailable() ? this.EnsureIFateBossModPreset() : string.Empty;
            if (bundled.Length == 0)
                throw new InvalidOperationException("Standard BossMod must be available to install the iFate FATE preset.");
            this.configuration.BossModCombatPresetName = bundled;
            this.configuration.BossModRotationPresetName = "";
            this.SetCombatEngine(CombatEngineKind.BossModReborn); // Persisted enum name; standard BossMod only.
            this.configuration.Save();
        }
        else if (action == "textadvance-enable")
        {
            if (!this.textAdvance.Available || !this.TryExecuteGameCommand("/at enable"))
                throw new InvalidOperationException("TextAdvance's supported enable command was unavailable.");
            var state = this.textAdvance.ReadState();
            this.pluginLog.Information("TextAdvance explicit enable: {State}", state);
            if (state.Enabled != true) throw new InvalidOperationException("TextAdvance did not report enabled after /at enable.");
        }
        else if (action == "textadvance-check")
        {
            var before = this.textAdvance.ReadState();
            var owned = this.textAdvance.Armed;
            var accepted = this.textAdvance.TryAcquire();
            var controlledState = this.textAdvance.State;
            var status = this.textAdvance.Status;
            if (!owned && accepted) this.textAdvance.Release();
            this.pluginLog.Information("TextAdvance live IPC check: accepted={Accepted}, status={Status}, released={Released}", accepted, status, !this.textAdvance.Armed);
            this.pluginLog.Information("TextAdvance readiness: before={Before}, controlled={Controlled}, after={After}, blockers={Blockers}", before, controlledState, this.textAdvance.State, string.Join(", ", this.textAdvance.BlockedBy));
            if (!accepted) throw new InvalidOperationException(status);
        }
        else if (action == "trace") _ = this.rotationSolverIpc.StartActionTrace();
        else if (action != "status") _ = this.HandleFarmingCommand(action);
        if (action == "status") this.TickCombatRuntimeDiagnostics();
        AtomicFile.WriteAllText(Path.Combine(directory, "control-response.json"), JsonSerializer.Serialize(new
        {
            Id = id, Action = action, TimestampUtc = DateTime.UtcNow,
            Running = this.configuration.EnableContinuousFateAutomation, Paused = this.farmingRun?.IsPaused,
            Fate = this.activeFateInteraction?.FateName, Status = this.farmingRunStatus,
            PluginPath = this.pluginInterface.AssemblyLocation.FullName,
            InstallBridge = 1,
            Teleport = new { PendingDestination = this.teleportHandoff.Destination?.Name,
                NativeRequestActive = ClientInterop.IsTeleportRequestActive(),
                Casting = this.objectTable.LocalPlayer?.IsCasting == true,
                BetweenAreas = this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas]
                    || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas51] },
            TextAdvance = new { this.textAdvance.Armed, this.textAdvance.State, this.textAdvance.BlockedBy, this.textAdvance.Status,
                DialogueVisible = this.HasVisibleNpcDialogue(), Dialogues = this.DescribeNpcDialogues() },
            ConfirmationPrompt = this.DescribeNpcConfirmation(),
            InstallerIcon = InstallerIconCache.Describe(this.pluginInterface),
            LoadedCopies = this.pluginInterface.InstalledPlugins.Count(p => p.InternalName == "iFate" && p.IsLoaded),
        }, new JsonSerializerOptions { WriteIndented = true }));
        this.pluginLog.Information("CLI control processed {Action}; running={Running}.", action, this.configuration.EnableContinuousFateAutomation);
    }
}
