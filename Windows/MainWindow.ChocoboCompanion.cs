using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly ChocoboCompanionService chocoboCompanion;
    private DateTime companionSummonRequestedUntil;
    private void TickChocoboCompanion()
    {
        if (this.maintenanceActive) return;
        var player = this.objectTable.LocalPlayer;
        var settings = this.configuration.ChocoboCompanion;
        var running = CompanionMaintenancePolicy.Allows(settings, this.configuration.EnableContinuousFateAutomation,
            this.farmingRun?.IsPaused == true, this.farmingBreak.Active, this.activeFateInteraction is not null,
            this.MovementAutomation.activeRoute is not null || this.FarmingTravelPending);
        var requested = DateTime.UtcNow < this.companionSummonRequestedUntil;
        var summonOnly = requested && !running;
        running |= requested;
        var ready = this.IsCompanionActionReady();
        this.chocoboCompanion.Tick(settings, running, ready, this.clientState.TerritoryType,
            this.playerState.ContentId, player?.ClassJob.Value.Role ?? 0, this.clientState.IsLoggedIn && this.playerState.IsLoaded, summonOnly);
        if (requested && this.chocoboCompanion.Active && !this.chocoboCompanion.Pending) this.companionSummonRequestedUntil = default;
    }

    private bool IsCompanionActionReady()
    {
        var player = this.objectTable.LocalPlayer;
        return player is { IsDead: false } && this.playerState.IsLoaded && this.clientState.IsLoggedIn
            && !this.IsAutomationSafetyLockoutActive() && !this.IsAnyFateDialogOpen()
            && !this.condition[ConditionFlag.BetweenAreas] && !this.condition[ConditionFlag.BetweenAreas51]
            && !this.condition[ConditionFlag.OccupiedInCutSceneEvent] && !this.condition[ConditionFlag.WatchingCutscene]
            && !this.condition[ConditionFlag.LoggingOut] && !this.condition[ConditionFlag.Casting]
            && !this.IsMountedOrMounting() && !this.condition[ConditionFlag.BoundByDuty];
    }
    private void ApplyCompanionStance(CompanionStance stance)
    {
        this.configuration.ChocoboCompanion.Stance = stance;
        this.configuration.Save();
        var desired = ChocoboCompanionController.Desired(this.configuration.ChocoboCompanion, this.objectTable.LocalPlayer?.ClassJob.Value.Role ?? 0);
        _ = this.chocoboCompanion.RequestStance(desired, this.IsCompanionActionReady());
    }
    private void DrawCompanionStanceSelector()
    {
        var progress = this.chocoboCompanion.ProgressMatches(this.playerState.ContentId)
            ? this.chocoboCompanion.Progress : HudProgressFormatting.Companion(0, 0, 0, 0, false);
        ImGui.TextWrapped(progress.Label);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(progress.Details);
        if (progress.Fraction is { } fraction) ImGui.ProgressBar(fraction, new System.Numerics.Vector2(-1, 5), "");
        var stance = (int)this.configuration.ChocoboCompanion.Stance;
        ImGui.TextUnformatted("Companion stance");
        ImGui.SetNextItemWidth(Math.Min(240, ImGui.GetContentRegionAvail().X));
        if (ImGui.Combo("##companionStance", ref stance, "Automatic\0Free\0Healer\0Defender\0Attacker\0Leave unchanged\0"))
            this.ApplyCompanionStance((CompanionStance)stance);
        ImGui.TextWrapped($"Current companion stance: {(this.chocoboCompanion.Active ? this.chocoboCompanion.ActualStance : "No active companion")}");
        ImGui.TextColored(this.DashboardMuted, this.chocoboCompanion.StanceStatus);
    }
    private void DrawChocoboCompanionSettings()
    {
        var s = this.configuration.ChocoboCompanion;
        var changed = false;
        void Toggle(string label, bool value, Action<bool> set)
        { if (ImGui.Checkbox(label, ref value)) { set(value); changed = true; } }
        Toggle("Enable companion management", s.Enabled, v => s.Enabled = v);
        Toggle("Automatically summon", s.AutoSummon, v => s.AutoSummon = v);
        Toggle("Automatically renew", s.AutoRenew, v => s.AutoRenew = v);
        Toggle("Automatically resummon", s.AutoResummon, v => s.AutoResummon = v);
        Toggle("Maintain between FATEs", s.BetweenFates, v => s.BetweenFates = v);
        Toggle("Maintain while waiting for FATEs", s.WhileWaiting, v => s.WhileWaiting = v);
        Toggle("Companion stock notifications", s.Notifications, v => s.Notifications = v);
        var renewal = s.RenewalMinutes;
        if (ImGui.SliderInt("Renew below minutes", ref renewal, 1, 29)) { s.RenewalMinutes = renewal; changed = true; }
        var stock = s.LowStock;
        if (ImGui.SliderInt("Low Greens stock", ref stock, 0, 99)) { s.LowStock = stock; changed = true; }
        void Stance(string label, CompanionStance value, Action<CompanionStance> set, bool automatic = true)
        {
            var index = (int)value;
            if (ImGui.Combo(label, ref index, "Automatic\0Free\0Healer\0Defender\0Attacker\0Leave unchanged\0"))
            { set(!automatic && index == 0 ? CompanionStance.Healer : (CompanionStance)index); changed = true; }
        }
        this.DrawCompanionStanceSelector();
        if (s.Stance == CompanionStance.Automatic)
        {
            Stance("Tank default", s.TankStance, v => s.TankStance = v, false);
            Stance("Damage job default", s.DamageStance, v => s.DamageStance = v, false);
            Stance("Healer default", s.HealerStance, v => s.HealerStance = v, false);
        }
        ImGui.TextWrapped(this.chocoboCompanion.Summary);
        ImGui.TextWrapped($"Desired: {this.chocoboCompanion.Desired} | Renewal: {s.RenewalMinutes}m | Pending: {this.chocoboCompanion.Pending}");
        ImGui.TextWrapped(this.chocoboCompanion.BlockedReason);
        if (this.chocoboCompanion.LastSuccess != default) ImGui.TextWrapped($"Last confirmed summon/renewal: {this.chocoboCompanion.LastSuccess:HH:mm:ss} UTC");
        if (changed) this.configuration.Save();
    }
}
