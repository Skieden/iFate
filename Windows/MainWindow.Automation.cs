using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private AutomationStageSnapshot automationStage = new(
        AutomationStageKind.Idle,
        "Idle",
        string.Empty,
        "No active route or interaction automation.",
        new Vector4(0.68f, 0.68f, 0.74f, 1f),
        DateTime.UtcNow);
    private readonly List<AutomationStageTransition> automationStageHistory = [];

    internal void UpdateAutomationStageSnapshot()
    {
        var next = this.BuildAutomationStageSnapshot();
        var sameStageIdentity = this.automationStage.Kind == next.Kind
            && string.Equals(this.automationStage.FateKey, next.FateKey, StringComparison.Ordinal)
            && string.Equals(this.automationStage.Label, next.Label, StringComparison.Ordinal);
        if (sameStageIdentity
            && string.Equals(this.automationStage.Detail, next.Detail, StringComparison.Ordinal))
        {
            return;
        }

        this.automationStage = next;
        if (sameStageIdentity)
        {
            return;
        }

        this.RecordActivity(
            next.Kind == AutomationStageKind.Idle || next.Kind == AutomationStageKind.Offline
                ? ActivityJournalOrigin.System
                : ActivityJournalOrigin.Automated,
            "Automation",
            $"Stage changed to {next.Label}",
            next.Detail,
            next.FateKey,
            next.FateName);
        this.automationStageHistory.Insert(0, new AutomationStageTransition(next.Label, next.FateName, next.Detail, next.UpdatedUtc));
        if (this.automationStageHistory.Count > 6)
        {
            this.automationStageHistory.RemoveRange(6, this.automationStageHistory.Count - 6);
        }
    }

    private AutomationStageSnapshot BuildAutomationStageSnapshot()
    {
        var now = DateTime.UtcNow;
        if (!this.clientState.IsLoggedIn)
        {
            return new AutomationStageSnapshot(
                AutomationStageKind.Offline,
                "Offline",
                string.Empty,
                "Waiting for a logged-in character before any FATE automation can run.",
                new Vector4(0.54f, 0.54f, 0.60f, 1f),
                now);
        }

        if (this.IsAutomationSafetyLockoutActive() && this.automationSafetyLockout is { } lockout)
        {
            var remainingSeconds = Math.Max(0d, (lockout.ExpiresUtc - now).TotalSeconds);
            var detail = remainingSeconds > 0d
                ? $"{lockout.Detail} Lockout clears in {Math.Ceiling(remainingSeconds):0}s."
                : lockout.Detail;
            return new AutomationStageSnapshot(
                AutomationStageKind.Lockout,
                "Safety lockout",
                string.Empty,
                detail,
                new Vector4(0.92f, 0.42f, 0.42f, 1f),
                now,
                lockout.FateName);
        }

        if (this.pendingPostFateMount is not null)
        {
            var detail = !string.IsNullOrWhiteSpace(this.routeActionStatus)
                ? this.routeActionStatus!
                : $"Mounting after {this.pendingPostFateMount.FateName} before any follow-up action.";
            return new AutomationStageSnapshot(
                AutomationStageKind.PostFateMount,
                "Post-fate mount",
                this.pendingPostFateMount.FateKey,
                detail,
                new Vector4(0.84f, 0.76f, 0.50f, 1f),
                now,
                this.pendingPostFateMount.FateName);
        }

        if (this.MovementAutomation.activeRouteTeleport is not null)
        {
            var detail = this.MovementAutomation.activeRouteTeleport.CompletedUtc is null
                ? $"Teleporting to {this.MovementAutomation.activeRouteTeleport.TeleportHint.Name} for {this.MovementAutomation.activeRoute?.FateName ?? "the selected FATE"}."
                : $"Teleport complete at {this.MovementAutomation.activeRouteTeleport.TeleportHint.Name}; waiting to resume navigation.";
            return new AutomationStageSnapshot(
                AutomationStageKind.Teleporting,
                this.MovementAutomation.activeRouteTeleport.CompletedUtc is null ? "Teleporting" : "Teleport handoff",
                this.MovementAutomation.activeRoute?.FateKey ?? string.Empty,
                detail,
                new Vector4(0.60f, 0.80f, 0.94f, 1f),
                now,
                this.MovementAutomation.activeRoute?.FateName ?? string.Empty);
        }

        if (this.MovementAutomation.activeArrival is not null)
        {
            var detail = this.IsInFlight() || this.IsDiving()
                ? $"Landing near {this.MovementAutomation.activeArrival.FateName}."
                : this.IsMountedOrMounting()
                    ? $"Dismounting near {this.MovementAutomation.activeArrival.FateName}."
                    : $"Final arrival checks are running near {this.MovementAutomation.activeArrival.FateName}.";
            return new AutomationStageSnapshot(
                AutomationStageKind.Arriving,
                this.IsInFlight() || this.IsDiving() ? "Landing" : "Arriving",
                this.MovementAutomation.activeArrival.FateKey,
                detail,
                new Vector4(0.84f, 0.76f, 0.50f, 1f),
                now,
                this.MovementAutomation.activeArrival.FateName);
        }

        if (this.activeFateInteraction is not null)
        {
            var interaction = this.activeFateInteraction;
            if (interaction.NativeCombatActive)
            {
                return new AutomationStageSnapshot(
                    AutomationStageKind.NativeCombat,
                    "iFate internal combat",
                    interaction.FateKey,
                    this.BuildNativeCombatDetail(interaction),
                    new Vector4(0.52f, 0.82f, 0.95f, 1f),
                    now,
                    interaction.FateName);
            }

            if (interaction.RotationSolverCombatActive)
            {
                return new AutomationStageSnapshot(
                    AutomationStageKind.RotationSolverCombat,
                    "Rotation Solver combat",
                    interaction.FateKey,
                    this.BuildRotationSolverCombatDetail(interaction),
                    new Vector4(0.93f, 0.58f, 0.36f, 1f),
                    now,
                    interaction.FateName);
            }

            if (interaction.WrathComboCombatActive)
            {
                return new AutomationStageSnapshot(
                    AutomationStageKind.WrathCombat,
                    "Wrath combat",
                    interaction.FateKey,
                    this.BuildWrathComboCombatDetail(interaction),
                    new Vector4(0.95f, 0.72f, 0.38f, 1f),
                    now,
                    interaction.FateName);
            }

            if (interaction.BossModCombatActive)
            {
                return new AutomationStageSnapshot(
                    AutomationStageKind.BossModCombat,
                    "BossMod combat",
                    interaction.FateKey,
                    this.BuildBossModCombatDetail(interaction),
                    new Vector4(0.78f, 0.54f, 0.92f, 1f),
                    now,
                    interaction.FateName);
            }

            var detail = this.BuildAutomationInteractionDetail(interaction);
            var label = "Watching prompt";
            var color = new Vector4(0.44f, 0.86f, 0.58f, 1f);

            if (this.IsAnyFateDialogOpen())
            {
                label = "Handling prompt";
            }
            else if (!interaction.LevelSyncCompleted && interaction.LevelSyncAttempts > 0)
            {
                label = "Level sync";
                color = new Vector4(0.68f, 0.80f, 0.95f, 1f);
            }
            else if (interaction.WorldInteractionAttempts > 0)
            {
                label = "Interacting";
            }

            return new AutomationStageSnapshot(
                AutomationStageKind.Interacting,
                label,
                interaction.FateKey,
                detail,
                color,
                now,
                interaction.FateName);
        }

        if (this.MovementAutomation.activeRoute is not null)
        {
            var label = "Route armed";
            var detail = !string.IsNullOrWhiteSpace(this.routeActionStatus)
                ? this.routeActionStatus!
                : $"Preparing a route to {this.MovementAutomation.activeRoute.FateName}.";
            var color = new Vector4(0.95f, 0.82f, 0.42f, 1f);

            if (this.MovementAutomation.routeNavigation.Task is not null)
            {
                label = "Pathfinding";
                detail = $"Requesting a navigation path to {this.MovementAutomation.activeRoute.FateName}.";
            }
            else if (this.MovementAutomation.routeNavigation.MountingUp)
            {
                label = "Mounting up";
                detail = $"Preparing mounted travel toward {this.MovementAutomation.activeRoute.FateName}.";
            }
            else if (this.MovementAutomation.routeNavigation.Stage != MovementAutomationService.RouteNavigationStage.Done
                || this.MovementAutomation.movementIpc.IsPathRunning()
                || this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress())
            {
                label = "Navigating";
                detail = !string.IsNullOrWhiteSpace(this.routeActionStatus)
                    ? this.routeActionStatus!
                    : $"Moving toward {this.MovementAutomation.activeRoute.FateName}.";
            }

            return new AutomationStageSnapshot(
                AutomationStageKind.Routing,
                label,
                this.MovementAutomation.activeRoute.FateKey,
                detail,
                color,
                now,
                this.MovementAutomation.activeRoute.FateName);
        }

        if (this.configuration.EnableContinuousFateAutomation || this.pendingFateChainContinuation is not null)
        {
            return new AutomationStageSnapshot(
            AutomationStageKind.Idle,
            "Auto farm armed",
            this.pendingFateChainContinuation?.FateKey ?? string.Empty,
            this.BuildContinuousFateAutomationDetail(),
            new Vector4(0.68f, 0.80f, 0.95f, 1f),
            now,
            this.pendingFateChainContinuation?.FateName ?? string.Empty);
        }

        var idleDetail = !string.IsNullOrWhiteSpace(this.routeActionStatus)
            ? this.routeActionStatus!
            : "No active route or interaction automation.";
        return new AutomationStageSnapshot(
            AutomationStageKind.Idle,
            "Idle",
            string.Empty,
            idleDetail,
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            now);
    }

    private string BuildAutomationInteractionDetail(FateInteractionState interaction)
    {
        var learningSuffix = string.IsNullOrWhiteSpace(interaction.LearnedCombatLabel)
            ? string.Empty
            : $" Read so far: {interaction.LearnedCombatLabel}.";

        if (this.IsAnyFateDialogOpen())
        {
            return $"Handling the FATE prompt for {interaction.FateName} now.{learningSuffix}";
        }

        if (!interaction.LevelSyncCompleted && interaction.LevelSyncAttempts > 0)
        {
            return $"Still syncing down for {interaction.FateName} ({interaction.LevelSyncAttempts}/3).{learningSuffix}";
        }

        if (interaction.NpcFateActionMoveActive && !string.IsNullOrWhiteSpace(interaction.NpcFateActionTargetName))
        {
            return $"Walking over to {interaction.NpcFateActionTargetName} for {interaction.FateName}.{learningSuffix}";
        }

        if (interaction.LastNpcFateActionTargetUtc != DateTime.MinValue && !string.IsNullOrWhiteSpace(interaction.NpcFateActionTargetName))
        {
            return $"Got {interaction.NpcFateActionTargetName} lined up for {interaction.FateName}; waiting on the interaction.{learningSuffix}";
        }

        if (interaction.WorldInteractionAttempts > 0)
        {
            return $"Still watching for the {interaction.FateName} prompt. Attempts so far: world {interaction.WorldInteractionAttempts}, UI {interaction.UiActionCount}.{learningSuffix}";
        }

        return $"Ready for {interaction.FateName}; waiting on the prompt, level sync, or something to interact with.{learningSuffix}";
    }

    private void DrawAutomationStageBoard()
    {
        this.UpdateAutomationStageSnapshot();

        var height = this.configuration.CompactWindow ? 176f : 212f;
        if (!this.BeginCollapsiblePanel("iFateAutomationStageBoard", "Automation stage", new Vector2(0f, height)))
        {
            return;
        }

        ImGui.TextColored(this.automationStage.Color, this.automationStage.Label);
        if (!string.IsNullOrWhiteSpace(this.automationStage.FateName))
        {
            ImGui.TextUnformatted(this.automationStage.FateName);
        }

        ImGui.TextWrapped(this.automationStage.Detail);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Updated {FormatSeenAgo(this.automationStage.UpdatedUtc)}");

        var hasActiveAutomation = this.HasAnyAutomationSessionArmed();
        var hasContinuousFateAutomation = this.HasContinuousFateAutomationArmed();
        ImGui.BeginDisabled(!hasActiveAutomation);
        if (ImGui.SmallButton(hasContinuousFateAutomation ? "Turn off continuous farming" : "Stop automation"))
        {
            if (hasContinuousFateAutomation)
            {
                this.StopContinuousFateAutomationFromUi();
            }
            else
            {
                this.StopRouteFromUi();
            }
        }
        ImGui.EndDisabled();

        if (this.automationStageHistory.Count > 1)
        {
            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Recent transitions");
            foreach (var transition in this.automationStageHistory.Skip(1))
            {
                var summary = string.IsNullOrWhiteSpace(transition.FateName)
                    ? transition.Label
                    : $"{transition.Label}: {transition.FateName}";
                ImGui.TextUnformatted(summary);
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{FormatSeenAgo(transition.Utc)}  |  {transition.Detail}");
            }
        }

        EndCollapsiblePanel();
    }

    private enum AutomationStageKind
    {
        Offline,
        Idle,
        Lockout,
        PostFateMount,
        Teleporting,
        Routing,
        Arriving,
        Interacting,
        NativeCombat,
        BossModCombat,
        WrathCombat,
        RotationSolverCombat,
    }

    private sealed record AutomationStageSnapshot(
        AutomationStageKind Kind,
        string Label,
        string FateKey,
        string Detail,
        Vector4 Color,
        DateTime UpdatedUtc,
        string FateName = "");

    private sealed record AutomationStageTransition(string Label, string FateName, string Detail, DateTime Utc);
}
