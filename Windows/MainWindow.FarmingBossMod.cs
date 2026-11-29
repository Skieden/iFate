using Dalamud.Bindings.ImGui;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly List<(string Preset, string Module, string Track)> farmingOwnedStrategies = [];
    private string farmingStrategyKey = "";
    private DateTime farmingStrategyRetry;
    private void ReleaseFarmingStrategies()
    {
        foreach (var entry in this.farmingOwnedStrategies) this.bossModIpc.ClearStrategy(entry.Preset, entry.Module, entry.Track);
        this.farmingOwnedStrategies.Clear(); this.farmingStrategyKey = "";
    }

    private void TickFarmingStrategies()
    {
        if (this.farmingRun is not { IsPaused: false } || this.farmingBreak.Active
            || this.activeFateInteraction is not { BossModCombatActive: true })
        { this.ReleaseFarmingStrategies(); return; }
        var s = this.configuration.FarmingRun;
        if (!s.TuneBossModMovement && !s.SummonChocobo && !s.CollectItemsAndHandIn) { this.ReleaseFarmingStrategies(); return; }
        if (!this.bossModIpc.TryGetActivePreset(out var preset) || string.IsNullOrEmpty(preset)
            || preset != this.activeFateInteraction.BossModOwnedPreset || !this.bossModIpc.CanClearStrategy) { this.ReleaseFarmingStrategies(); return; }
        var key = $"{preset}:{this.activeFateInteraction.FateKey}:{this.activeFateInteraction.BossModCollectionFallback}";
        if (key == this.farmingStrategyKey || DateTime.UtcNow < this.farmingStrategyRetry) return;
        this.ReleaseFarmingStrategies();
        this.farmingStrategyRetry = DateTime.UtcNow.AddSeconds(10);
        bool Own(string module, string track, string option)
        {
            if (!this.bossModIpc.SetStrategy(preset, module, track, option)) return false;
            this.farmingOwnedStrategies.Add((preset, module, track)); return true;
        }
        string Roll(string[] options, int min, int max) { min = Math.Clamp(min, 0, options.Length - 1); max = Math.Clamp(max, min, options.Length - 1); return options[Random.Shared.Next(min, max + 1)]; }
        var success = true;
        if (s.TuneBossModMovement && !this.activeFateInteraction.BossModCollectionFallback)
        {
            const string module = "BossMod.Autorotation.MiscAI.NormalMovement";
            success = Own(module, "SeparateDodgeDelay", "Enabled")
                && Own(module, "DodgeDelayMovement", Roll(["None", "Short", "Long"], s.DodgeDelayMinimum, s.DodgeDelayMaximum))
                && Own(module, "DelayMovement", Roll(["None", "Short", "Long"], s.MoveDelayMinimum, s.MoveDelayMaximum))
                && Own(module, "ForbiddenZoneCushion", Roll(["None", "Small", "Medium", "Large"], s.HazardMarginMinimum, s.HazardMarginMaximum));
        }
        if (s.CollectItemsAndHandIn && this.activeFateInteraction.Behavior == FateBehaviorType.CollectionObjective)
        {
            // iFate owns these objectives; avoid competing movement/hand-in requests from FateUtils.
            var option = this.activeFateInteraction.BossModCollectionFallback ? "Enabled" : "Disabled";
            success &= Own("BossMod.Autorotation.MiscAI.FateUtils", "Hand-in", option);
            success &= Own("BossMod.Autorotation.MiscAI.FateUtils", "Collect", option);
            if (this.activeFateInteraction.BossModCollectionFallback)
                success &= Own("BossMod.Autorotation.MiscAI.NormalMovement", "Destination", "Pathfind");
        }
        if (this.configuration.ChocoboCompanion.Enabled) success &= Own("BossMod.Autorotation.MiscAI.FateUtils", "Chocobo", "Disabled");
        else if (s.SummonChocobo) success &= Own("BossMod.Autorotation.MiscAI.FateUtils", "Chocobo", "Enabled");
        if (success) this.farmingStrategyKey = key;
        else { this.ReleaseFarmingStrategies(); this.farmingRunStatus = "BossMod preset lacks requested FATE helper or movement strategies."; }
    }

    private void DrawFarmingBossModSettings()
    {
        var s = this.configuration.FarmingRun; var changed = false;
        var enabled = s.TuneBossModMovement; if (ResponsiveCheckbox(this.FarmingLabel("Vary BossMod movement for each FATE"), ref enabled)) { s.TuneBossModMovement = enabled; changed = true; }
        int Range(string label, int value, string choices) { ImGui.TextWrapped(this.FarmingLabel(label)); ImGui.SetNextItemWidth(-1); if (ImGui.Combo("##" + label, ref value, choices)) changed = true; return value; }
        s.DodgeDelayMinimum = Range("Minimum dodge delay", s.DodgeDelayMinimum, this.FarmingChoices("None\0Short\0Long\0"));
        s.DodgeDelayMaximum = Range("Maximum dodge delay", s.DodgeDelayMaximum, this.FarmingChoices("None\0Short\0Long\0"));
        s.MoveDelayMinimum = Range("Minimum movement delay", s.MoveDelayMinimum, this.FarmingChoices("None\0Short\0Long\0"));
        s.MoveDelayMaximum = Range("Maximum movement delay", s.MoveDelayMaximum, this.FarmingChoices("None\0Short\0Long\0"));
        s.HazardMarginMinimum = Range("Minimum hazard margin", s.HazardMarginMinimum, this.FarmingChoices("None\0Small\0Medium\0Large\0"));
        s.HazardMarginMaximum = Range("Maximum hazard margin", s.HazardMarginMaximum, this.FarmingChoices("None\0Small\0Medium\0Large\0"));
        enabled = s.SummonChocobo; if (ResponsiveCheckbox(this.FarmingLabel("BossMod FATE helper: summon chocobo"), ref enabled)) { s.SummonChocobo = enabled; changed = true; }
        enabled = s.LimitViperDashDistance; if (ResponsiveCheckbox("Control Viper Slither minimum distance (BossMod)", ref enabled)) { s.LimitViperDashDistance = enabled; changed = true; }
        if (s.LimitViperDashDistance)
        {
            var distance = s.ViperDashMinimumDistance;
            if (ImGui.SliderInt("Slither minimum distance (metres)", ref distance, 3, 15)) { s.ViperDashMinimumDistance = distance; changed = true; }
            ImGui.TextWrapped("Only the active Viper job uses this strategy, from the selected target's hitbox up to 20m. Dodging blocks it. RSR controls its own movement skills.");
        }
        enabled = s.GenerateBossModObstacleMaps;
        if (ResponsiveCheckbox("Generate temporary BossMod FATE obstacle maps", ref enabled))
        { s.GenerateBossModObstacleMaps = enabled; changed = true; if (!enabled) this.ReleaseFateObstacleMap(); }
        ImGui.TextWrapped(this.fateObstacleStatus);
        if (s.GenerateBossModObstacleMaps) ImGui.TextWrapped("BossMod performs map generation on the game framework thread; generation can briefly affect frame time. This option is off by default.");
        if (ImGui.Button("Clear rejected obstacle-map locations")) { this.fateObstacleBlacklist.Clear(); this.fateObstacleAttempt = ""; }

        ImGui.TextWrapped(this.FarmingText("Requires a preset containing NormalMovement and/or FateUtils. Overrides are temporary and released when the run pauses or ends."));
        if (changed)
        {
            s.DodgeDelayMaximum = Math.Max(s.DodgeDelayMinimum, s.DodgeDelayMaximum);
            s.MoveDelayMaximum = Math.Max(s.MoveDelayMinimum, s.MoveDelayMaximum);
            s.HazardMarginMaximum = Math.Max(s.HazardMarginMinimum, s.HazardMarginMaximum);
            this.ReleaseFarmingStrategies(); this.farmingStrategyRetry = DateTime.MinValue;
            this.ReleaseViperDashStrategy();
            this.configuration.Save();
        }
    }
}
