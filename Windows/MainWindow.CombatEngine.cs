using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private bool ShouldRetainFateInteractionState()
        => this.configuration.AutoAcceptFateDialogs
            || this.configuration.AutoInteractFateTargets
            || this.configuration.AutoLevelSyncAtFates
            || this.configuration.CombatEngine != CombatEngineKind.Manual;

    private string BuildCombatEngineSummary()
        => this.configuration.CombatEngine switch
        {
            CombatEngineKind.AdaptiveHybrid => this.BuildAdaptiveCombatEngineSummary(),
            CombatEngineKind.InternalTactical => this.BuildNativeCombatEngineSummary(),
            CombatEngineKind.BossModReborn => this.BuildBossModCombatEngineSummary(),
            CombatEngineKind.WrathCombo => this.BuildWrathComboCombatEngineSummary(),
            CombatEngineKind.RotationSolverReborn => this.BuildRotationSolverCombatEngineSummary(),
            _ => "Combat remains manual.",
        };

    private void DrawCombatEngineSettings()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Combat engine");

        var selectedEngine = this.configuration.CombatEngine;
        if (ImGui.BeginCombo("Combat backend", GetCombatEngineDisplayName(selectedEngine)))
        {
            foreach (var engine in Enum.GetValues<CombatEngineKind>())
            {
                var isSelected = engine == selectedEngine;
                if (ImGui.Selectable(GetCombatEngineDisplayName(engine), isSelected))
                {
                    this.SetCombatEngine(engine);
                    selectedEngine = engine;
                }

                if (isSelected)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Only one combat engine can be armed at a time. Switching engines releases the current handoff before the next one activates.");

        var adaptiveLearning = this.configuration.EnableAdaptiveCombatLearning;
        if (ImGui.Checkbox("Adaptive combat learning", ref adaptiveLearning))
        {
            this.configuration.EnableAdaptiveCombatLearning = adaptiveLearning;
            this.configuration.Save();
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Learns whether a FATE usually aggros on approach, waits for a pull, or collapses into dense swarms, then tightens handoff posture around successful runs.");

        if (this.configuration.LearningDatabase.Count > 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Learned encounters: {this.configuration.LearningDatabase.Count}");
        }

        switch (this.configuration.CombatEngine)
        {
            case CombatEngineKind.AdaptiveHybrid:
                this.DrawAdaptiveCombatEngineSettings();
                break;
            case CombatEngineKind.InternalTactical:
                this.DrawNativeCombatEngineSettings();
                break;
            case CombatEngineKind.BossModReborn:
                this.DrawBossModEngineSettings();
                break;
            case CombatEngineKind.WrathCombo:
                this.DrawWrathComboEngineSettings();
                break;
            case CombatEngineKind.RotationSolverReborn:
                this.DrawRotationSolverEngineSettings();
                break;
            default:
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Manual combat is selected. iFate will stop after routing, landing, prompts, and level sync.");
                break;
        }
    }

    private void SetCombatEngine(CombatEngineKind nextEngine)
    {
        if (this.configuration.CombatEngine == nextEngine)
        {
            return;
        }

        this.configuration.CombatEngine = nextEngine;
        this.configuration.EnableBossModCombatEngine = nextEngine == CombatEngineKind.BossModReborn;
        this.configuration.Save();

        if (this.activeFateInteraction is { } interaction && (interaction.BossModCombatActive || interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive))
        {
            this.StopAnyCombatSession(interaction, $"Combat engine switched to {GetCombatEngineDisplayName(nextEngine)}.", clearInteraction: false);
        }
    }

    private static string GetCombatEngineDisplayName(CombatEngineKind engine)
        => engine switch
        {
            CombatEngineKind.AdaptiveHybrid => "iFate Adaptive",
            CombatEngineKind.InternalTactical => "iFate Internal",
            CombatEngineKind.BossModReborn => "BossMod Reborn",
            CombatEngineKind.WrathCombo => "Wrath Combo",
            CombatEngineKind.RotationSolverReborn => "Rotation Solver Reborn",
            _ => "Manual",
        };

    private bool TryActivateConfiguredCombatEngine(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction)
    {
        if (liveFate is null)
        {
            return false;
        }

        this.RefreshCombatLearningDecision(interaction);

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is not null && !this.IsCombatEnginePositionEligible(interaction, liveFate, localPlayer.Position))
        {
            if (this.configuration.CombatEngine == CombatEngineKind.RotationSolverReborn)
            {
                this.LogRotationSolverStatus(interaction, $"Rotation Solver Reborn is waiting for {interaction.FateName}; the player is outside the live FATE bounds.", warning: false);
            }

            return false;
        }

        return this.configuration.CombatEngine switch
        {
            CombatEngineKind.AdaptiveHybrid => this.TryActivateAdaptiveCombat(interaction, liveFate, preferNpcInteraction),
            CombatEngineKind.InternalTactical => this.TryActivateNativeCombat(interaction, liveFate, preferNpcInteraction),
            CombatEngineKind.BossModReborn => interaction.SuppressBossModForCurrentEncounter
                ? this.TryActivateBossModFallbackCombat(interaction, liveFate, preferNpcInteraction)
                : !this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.BossModReborn)
                    ? this.TryActivateBossModCombat(interaction, liveFate, preferNpcInteraction)
                    : this.LogCombatLearningHold(interaction, "BossMod Reborn") && false,
            CombatEngineKind.WrathCombo => this.TryActivateWrathComboCombat(interaction, liveFate, preferNpcInteraction),
            CombatEngineKind.RotationSolverReborn => !this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.RotationSolverReborn)
                ? this.TryActivateRotationSolverCombat(interaction, liveFate, preferNpcInteraction)
                : this.LogCombatLearningHold(interaction, "Rotation Solver Reborn") && false,
            _ => false,
        };
    }

    private bool IsCombatEnginePositionEligible(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
    {
        if (this.IsPlayerWithinActiveFateBounds(playerPosition, liveFate, interaction.Destination))
        {
            return true;
        }

        if (!this.condition[ConditionFlag.InCombat])
        {
            return false;
        }

        return this.GetNearbyFateBattleTargets(liveFate, playerPosition).Count > 0;
    }

    private void ProcessActiveCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        if (interaction.RotationSolverCombatActive)
        {
            this.ProcessRotationSolverCombatSession(interaction, liveFate);
            return;
        }

        if (interaction.WrathComboCombatActive)
        {
            this.ProcessWrathComboCombatSession(interaction, liveFate);
            return;
        }

        if (interaction.BossModCombatActive)
        {
            this.ProcessBossModCombatSession(interaction, liveFate);
            return;
        }

        if (interaction.NativeCombatActive)
        {
            this.ProcessNativeCombatSession(interaction, liveFate);
        }
    }

    private void StopAnyCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
    {
        if (interaction.RotationSolverCombatActive)
        {
            this.StopRotationSolverCombatSession(interaction, statusMessage, clearInteraction);
            return;
        }

        if (interaction.WrathComboCombatActive)
        {
            this.StopWrathComboCombatSession(interaction, statusMessage, clearInteraction);
            return;
        }

        if (interaction.BossModCombatActive)
        {
            this.StopBossModCombatSession(interaction, statusMessage, clearInteraction);
            return;
        }

        if (interaction.NativeCombatActive)
        {
            this.StopNativeCombatSession(interaction, statusMessage, clearInteraction);
            return;
        }

        if (clearInteraction && ReferenceEquals(this.activeFateInteraction, interaction))
        {
            this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
            this.ReleaseActiveFateInteractionReference(interaction);
        }
    }
}