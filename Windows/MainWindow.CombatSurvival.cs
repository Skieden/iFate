using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using iFate.Services;
using static iFate.Windows.FateDisplayHelpers;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double CombatSurvivalActionRetrySeconds = 0.4d;
    private const float CombatSurvivalSecondWindThreshold = 0.58f;
    private const float CombatSurvivalTroubadourThreshold = 0.76f;
    private const float CombatSurvivalPaladinMitigationThreshold = 0.76f;
    private const float CombatSurvivalPaladinClemencyThreshold = 0.58f;
    private const float CombatSurvivalPaladinInvulnerabilityThreshold = 0.24f;
    private const float CombatSurvivalEmergencyRetreatThreshold = 0.40f;
    private const float CombatSurvivalEmergencyRange = 22f;
    private const float CombatSurvivalThreatRadius = 9f;
    private const int CombatSurvivalTroubadourThreatCount = 3;
    private const int CombatSurvivalPaladinThreatCount = 3;

    private readonly Dictionary<string, uint> combatSupportActionIds = new(StringComparer.OrdinalIgnoreCase);

    private CombatSurvivalSnapshot EvaluateSharedCombatSurvival(
        FateInteractionState interaction,
        Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter localPlayer,
        IReadOnlyList<IBattleChara> nearbyTargets,
        CombatHazardSnapshot? hazard,
        float desiredRange)
    {
        var hpRatio = localPlayer.MaxHp > 0 ? (float)localPlayer.CurrentHp / localPlayer.MaxHp : 1f;
        var nearbyThreats = nearbyTargets.Count(candidate => Vector2.Distance(candidate.Position.ToVector2(), localPlayer.Position.ToVector2()) <= CombatSurvivalThreatRadius);
        this.TryUseCombatSurvivalActions(interaction, localPlayer, hpRatio, nearbyThreats, hazard is not null);

        var shouldEmergencyRetreat = desiredRange >= 10f
            && hpRatio <= CombatSurvivalEmergencyRetreatThreshold
            && (hazard is not null || nearbyThreats >= CombatMobilityThreatThreshold);
        return new CombatSurvivalSnapshot(
            hpRatio,
            nearbyThreats,
            shouldEmergencyRetreat,
            shouldEmergencyRetreat ? MathF.Max(desiredRange, CombatSurvivalEmergencyRange) : desiredRange);
    }

    private void TryUseCombatSurvivalActions(
        FateInteractionState interaction,
        Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter localPlayer,
        float hpRatio,
        int nearbyThreats,
        bool hazardActive)
    {
        // The active full job rotation owns ability execution; do not weave competing native actions over it.
        if (interaction.RotationSolverCombatActive || interaction.BossModCombatActive || interaction.WrathComboCombatActive) return;
        if ((DateTime.UtcNow - interaction.LastCombatSurvivalActionAttemptUtc).TotalSeconds < CombatSurvivalActionRetrySeconds)
        {
            return;
        }

        interaction.LastCombatSurvivalActionAttemptUtc = DateTime.UtcNow;
        var localPlayerId = localPlayer.GameObjectId;
        var hpPercent = hpRatio * 100f;

        if (hpRatio <= CombatSurvivalSecondWindThreshold)
        {
            var secondWindId = this.ResolveCombatSupportActionId("second_wind", ["Second Wind"]);
            if (secondWindId != 0 && this.TryUseCombatSupportAction(secondWindId, localPlayerId))
            {
                this.SetRouteActionStatus($"Used Second Wind at {hpPercent:F0}% HP.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                this.pluginLog?.Information("Combat survival used Second Wind at {HpPercent:F0}% HP during {FateName}.", hpPercent, interaction.FateName);
                return;
            }
        }

        if (IsPaladinJob(localPlayer.ClassJob.RowId)
            && this.TryUsePaladinCombatSurvivalActions(interaction, localPlayerId, hpRatio, hpPercent, nearbyThreats, hazardActive))
        {
            return;
        }

        if (IsBardJob(localPlayer.ClassJob.RowId)
            && hpRatio <= CombatSurvivalTroubadourThreshold
            && (hazardActive || nearbyThreats >= CombatSurvivalTroubadourThreatCount))
        {
            var troubadourId = this.ResolveCombatSupportActionId("troubadour", ["Troubadour"]);
            if (troubadourId != 0 && this.TryUseCombatSupportAction(troubadourId, localPlayerId))
            {
                this.SetRouteActionStatus($"Used Troubadour at {hpPercent:F0}% HP under heavy pressure.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                this.pluginLog?.Information(
                    "Combat survival used Troubadour at {HpPercent:F0}% HP during {FateName}; nearbyThreats={Threats}, hazard={HazardActive}",
                    hpPercent,
                    interaction.FateName,
                    nearbyThreats,
                    hazardActive);
            }
        }
    }

    private bool TryUsePaladinCombatSurvivalActions(
        FateInteractionState interaction,
        ulong localPlayerId,
        float hpRatio,
        float hpPercent,
        int nearbyThreats,
        bool hazardActive)
    {
        if (hpRatio <= CombatSurvivalPaladinInvulnerabilityThreshold
            && (hazardActive || nearbyThreats >= CombatSurvivalPaladinThreatCount)
            && this.TryUseCombatSupportAction("hallowed_ground", ["Hallowed Ground"], localPlayerId, out var invulnerabilityAction))
        {
            this.SetRouteActionStatus($"Used {invulnerabilityAction} at {hpPercent:F0}% HP under lethal pressure.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            this.pluginLog?.Information(
                "Combat survival used {ActionName} at {HpPercent:F0}% HP during {FateName}; nearbyThreats={Threats}, hazard={HazardActive}",
                invulnerabilityAction,
                hpPercent,
                interaction.FateName,
                nearbyThreats,
                hazardActive);
            return true;
        }

        if (hpRatio <= CombatSurvivalPaladinMitigationThreshold
            && (hazardActive || nearbyThreats >= CombatSurvivalPaladinThreatCount))
        {
            if (this.TryUseCombatSupportAction("holy_sheltron", ["Holy Sheltron", "Sheltron"], localPlayerId, out var sheltronAction)
                || this.TryUseCombatSupportAction("sentinel", ["Sentinel"], localPlayerId, out sheltronAction)
                || this.TryUseCombatSupportAction("rampart", ["Rampart"], localPlayerId, out sheltronAction))
            {
                this.SetRouteActionStatus($"Used {sheltronAction} at {hpPercent:F0}% HP under heavy pressure.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                this.pluginLog?.Information(
                    "Combat survival used {ActionName} at {HpPercent:F0}% HP during {FateName}; nearbyThreats={Threats}, hazard={HazardActive}",
                    sheltronAction,
                    hpPercent,
                    interaction.FateName,
                    nearbyThreats,
                    hazardActive);
                return true;
            }
        }

        if (hpRatio <= CombatSurvivalPaladinClemencyThreshold
            && this.TryUseCombatSupportAction("clemency", ["Clemency"], localPlayerId, out var clemencyAction))
        {
            this.SetRouteActionStatus($"Cast {clemencyAction} at {hpPercent:F0}% HP.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            this.pluginLog?.Information("Combat survival used {ActionName} at {HpPercent:F0}% HP during {FateName}.", clemencyAction, hpPercent, interaction.FateName);
            return true;
        }

        return false;
    }

    private bool TryUseCombatSupportAction(uint actionId, ulong targetId)
    {
        return ClientInterop.IsActionReady(ActionType.Action, actionId, targetId)
            && ClientInterop.UseAction(ActionType.Action, actionId, targetId);
    }

    private bool TryUseCombatSupportAction(string cacheKey, IReadOnlyList<string> aliases, ulong targetId, out string actionName)
    {
        actionName = string.Empty;

        var actionId = this.ResolveCombatSupportActionId(cacheKey, aliases);
        if (actionId == 0 || !this.TryUseCombatSupportAction(actionId, targetId))
        {
            return false;
        }

        actionName = this.GetCombatSupportActionName(actionId);
        return true;
    }

    private uint ResolveCombatSupportActionId(string cacheKey, IReadOnlyList<string> aliases)
    {
        if (this.combatSupportActionIds.TryGetValue(cacheKey, out var cachedActionId))
        {
            return cachedActionId;
        }

        if (aliases.Count == 0)
        {
            return 0;
        }

        var aliasSet = aliases
            .Select(NormalizeLookupText)
            .Where(alias => !string.IsNullOrWhiteSpace(alias))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (aliasSet.Count == 0)
        {
            return 0;
        }

        var actionSheet = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        if (actionSheet is null)
        {
            return 0;
        }

        foreach (var action in actionSheet)
        {
            if (action.RowId == 0)
            {
                continue;
            }

            var normalizedName = NormalizeLookupText(action.Name.ToString());
            if (!aliasSet.Contains(normalizedName))
            {
                continue;
            }

            this.combatSupportActionIds[cacheKey] = action.RowId;
            return action.RowId;
        }

        this.combatSupportActionIds[cacheKey] = 0;
        return 0;
    }

    private string GetCombatSupportActionName(uint actionId)
    {
        var row = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(actionId);
        var name = row?.Name.ToString();
        return string.IsNullOrWhiteSpace(name)
            ? $"Action {actionId}"
            : name;
    }

    private static bool IsBardJob(uint jobId)
        => jobId is 5u or 23u;

    private static bool IsPaladinJob(uint jobId)
        => jobId is 1u or 19u;

    private readonly record struct CombatSurvivalSnapshot(
        float HpRatio,
        int NearbyThreats,
        bool ShouldEmergencyRetreat,
        float DesiredRange);
}
