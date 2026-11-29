using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private IAddonLifecycle? farmingLifecycle;
    private bool farmingDutyReady;
    private bool farmingProfilePending = true;
    private string farmingProfileName = "";
    private string farmingSelectedProfile = "";
    private string farmingProfileStatus = "";

    internal void BindFarmingLifecycle(IAddonLifecycle lifecycle)
    {
        this.farmingLifecycle = lifecycle;
        using var rollback = new StartupCleanup(ex => this.pluginLog.Warning(ex, "Farming listeners rollback failed."));
        this.condition.ConditionChange += this.OnFarmingConditionChanged;
        rollback.Add(() => this.condition.ConditionChange -= this.OnFarmingConditionChanged);
        lifecycle.RegisterListener(AddonEvent.PostSetup, "ContentsFinderConfirm", this.OnFarmingDutyReady);
        rollback.Add(() => lifecycle.UnregisterListener(AddonEvent.PostSetup, "ContentsFinderConfirm", this.OnFarmingDutyReady));
        lifecycle.RegisterListener(AddonEvent.PreFinalize, "ContentsFinderConfirm", this.OnFarmingDutyReady);
        rollback.Add(() => lifecycle.UnregisterListener(AddonEvent.PreFinalize, "ContentsFinderConfirm", this.OnFarmingDutyReady));
        this.clientState.Login += this.OnFarmingLogin;
        rollback.Add(() => this.clientState.Login -= this.OnFarmingLogin);
        this.farmingDutyReady = AddonInterop.IsAddonVisibleAndReady(this.gameGui.GetAddonByName("ContentsFinderConfirm"));
        foreach (var name in new[] { "Materialize", "MaterializeDialog" })
        foreach (var e in new[] { AddonEvent.PostSetup, AddonEvent.PostRefresh, AddonEvent.PreFinalize })
        {
            lifecycle.RegisterListener(e, name, this.OnMaintenanceAddon);
            rollback.Add(() => lifecycle.UnregisterListener(e, name, this.OnMaintenanceAddon));
        }
        this.gameInventory.InventoryChanged += this.OnMaintenanceInventoryChanged;
        rollback.Add(() => this.gameInventory.InventoryChanged -= this.OnMaintenanceInventoryChanged);
        rollback.Commit();
    }

    private void OnFarmingLogin() => this.farmingProfilePending = true;
    private void SnapshotFarmingDutyReady() => this.farmingDutyReady = AddonInterop.IsAddonVisibleAndReady(this.gameGui.GetAddonByName("ContentsFinderConfirm"));
    private void OnFarmingDutyReady(AddonEvent e, AddonArgs args)
    {
        if (this.disposed) return;
        try
        {
            this.farmingDutyReady = e == AddonEvent.PostSetup;
            if (this.farmingDutyReady && this.configuration.FarmingRun.PauseOnDutyReady)
            {
                if (this.farmingRun is not null) this.PauseForDuty(false);
                else if (this.configuration.EnableContinuousFateAutomation) this.StopEverythingFromUi("Duty ready");
                if (this.dutyReturnRun is null) this.farmingRunStatus = "Duty ready; resume manually after the prompt clears.";
            }
        }
        catch (Exception ex) { this.pluginLog.Warning(ex, "Duty-ready pause failed."); }
    }

    private string? FarmingGuardReason()
    {
        var settings = this.configuration.FarmingRun;
        if (settings.PauseOnDutyReady && this.farmingDutyReady) return "Duty ready; clear the prompt before resuming.";
        if (settings.PauseWhenPartyElsewhere && FarmingComparisonPolicies.PartyElsewhere(this.clientState.TerritoryType,
            this.partyList.Select(p => p.Territory.RowId).ToArray())) return "Party territory differs or is unknown; paused.";
        return null;
    }

    private void ApplyPendingCharacterFarmingProfile()
    {
        if (!this.farmingProfilePending || this.playerState.ContentId == 0) return;
        this.farmingProfilePending = false;
        if (this.farmingRun is not null || this.configuration.EnableContinuousFateAutomation || this.HasAnyActiveAutomationSession()) return;
        if (!this.configuration.AutoApplyCharacterFarmingProfile
            || !this.configuration.CharacterFarmingProfiles.TryGetValue(this.playerState.ContentId, out var id)) return;
        var profile = this.configuration.FarmingProfiles.FirstOrDefault(p => p.Id == id);
        if (profile is not null) this.ApplyFarmingProfile(profile);
    }

    private void ApplyFarmingProfile(FarmingPlanProfile profile)
    {
        try
        {
            var previous = this.configuration.FarmingRun;
            this.configuration.FarmingRun = FarmingPlanProfiles.Read(profile, previous);
            try { this.configuration.Save(); } catch { this.configuration.FarmingRun = previous; throw; }
            this.RefreshFarmingAutomaticPlan();
            this.farmingProfileStatus = $"Applied {profile.Name}; start the run explicitly.";
        }
        catch (Exception ex) { this.farmingProfileStatus = "Profile was not applied: " + ex.Message; }
    }

    private void DrawFarmingProfiles()
    {
        if (!ImGui.CollapsingHeader("Saved farming profiles")) return;
        var busy = this.farmingRun is not null || this.configuration.EnableContinuousFateAutomation || this.HasAnyActiveAutomationSession();
        ImGui.BeginDisabled(busy);
        try
        {
            ImGui.InputText("Profile name", ref this.farmingProfileName, 64);
            if (ImGui.Button("Save current plan") && this.configuration.FarmingProfiles.Count < 30)
            {
                try
                {
                    var profile = FarmingPlanProfiles.Capture(this.farmingProfileName, this.configuration.FarmingRun);
                    this.configuration.FarmingProfiles.Add(profile); this.farmingSelectedProfile = profile.Id;
                    this.configuration.Save(); this.farmingProfileStatus = "Plan saved.";
                }
                catch (Exception ex) { this.farmingProfileStatus = ex.Message; }
            }
            var selected = this.configuration.FarmingProfiles.FirstOrDefault(p => p.Id == this.farmingSelectedProfile);
            if (ImGui.BeginCombo("Saved profile", selected?.Name ?? "Choose profile"))
            {
                foreach (var profile in this.configuration.FarmingProfiles)
                    if (ImGui.Selectable($"{profile.Name}##{profile.Id}", profile == selected)) this.farmingSelectedProfile = profile.Id;
                ImGui.EndCombo();
            }
            if (selected is not null)
            {
                if (ImGui.Button("Apply plan")) this.ApplyFarmingProfile(selected);
                ImGui.SameLine();
                if (ImGui.Button("Assign to this character") && this.playerState.ContentId != 0)
                { this.configuration.CharacterFarmingProfiles[this.playerState.ContentId] = selected.Id; this.configuration.Save(); }
                ImGui.SameLine();
                if (ImGui.Button("Delete profile"))
                {
                    this.configuration.FarmingProfiles.Remove(selected);
                    foreach (var key in this.configuration.CharacterFarmingProfiles.Where(p => p.Value == selected.Id).Select(p => p.Key).ToArray())
                        this.configuration.CharacterFarmingProfiles.Remove(key);
                    this.configuration.Save();
                }
            }
            if (this.configuration.CharacterFarmingProfiles.TryGetValue(this.playerState.ContentId, out var assigned))
            {
                var assignedName = this.configuration.FarmingProfiles.FirstOrDefault(p => p.Id == assigned)?.Name ?? "Unavailable profile";
                ImGui.TextWrapped($"This character: {assignedName}");
                if (ImGui.Button("Clear character assignment")) { this.configuration.CharacterFarmingProfiles.Remove(this.playerState.ContentId); this.configuration.Save(); }
            }
            var automatic = this.configuration.AutoApplyCharacterFarmingProfile;
            if (ImGui.Checkbox("Apply assigned plan on login while idle", ref automatic))
            { this.configuration.AutoApplyCharacterFarmingProfile = automatic; this.configuration.Save(); }
            ImGui.TextWrapped("Profiles never start a run. Inventory maintenance opt-ins, finish actions, commands, history and recovery state remain unchanged.");
            ImGui.TextWrapped(this.farmingProfileStatus);
        }
        finally { ImGui.EndDisabled(); }
    }

    private void ReleaseFarmingListeners()
    {
        this.CancelDutyReturn();
        this.condition.ConditionChange -= this.OnFarmingConditionChanged;
        this.clientState.Login -= this.OnFarmingLogin;
        this.gameInventory.InventoryChanged -= this.OnMaintenanceInventoryChanged;
        if (this.farmingLifecycle is { } lifecycle)
        {
            void Release(System.Action action) { try { action(); } catch (Exception ex) { try { this.pluginLog.Warning(ex, "Farming listener cleanup failed; continuing."); } catch { } } }
            Release(() => lifecycle.UnregisterListener(AddonEvent.PostSetup, "ContentsFinderConfirm", this.OnFarmingDutyReady));
            Release(() => lifecycle.UnregisterListener(AddonEvent.PreFinalize, "ContentsFinderConfirm", this.OnFarmingDutyReady));
            foreach (var name in new[] { "Materialize", "MaterializeDialog" })
            foreach (var e in new[] { AddonEvent.PostSetup, AddonEvent.PostRefresh, AddonEvent.PreFinalize })
                Release(() => lifecycle.UnregisterListener(e, name, this.OnMaintenanceAddon));
        }
    }
}
