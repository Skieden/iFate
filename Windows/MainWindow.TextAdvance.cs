using System.Numerics;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private string textAdvanceFateKey = "";
    private bool HasVisibleNpcDialogue()
    {
        foreach (var name in new[] { "Talk", "SelectString", "SelectIconString", "SelectYesno", "Request", "ContextIconMenu" })
        {
            var addon = this.gameGui.GetAddonByName(name, 1);
            if (AddonInterop.IsAddonVisibleAndReady(addon)) return true;
        }
        return false;
    }
    private Dictionary<string, bool> DescribeNpcDialogues()
        => new[] { "Talk", "SelectString", "SelectIconString", "SelectYesno", "Request", "ContextIconMenu" }
            .ToDictionary(name => name, name => AddonInterop.IsAddonVisibleAndReady(this.gameGui.GetAddonByName(name, 1)));
    private string? DescribeNpcConfirmation()
    {
        var addon = this.gameGui.GetAddonByName("SelectYesno", 1);
        return AddonInterop.IsAddonVisibleAndReady(addon) ? AddonInterop.ReadYesNoPrompt(addon) : null;
    }
    private bool AcquireVendorTextAdvance()
    {
        if (this.textAdvance.TryAcquire() && this.textAdvance.VerifyReady()) { this.textAdvanceFateKey = "vendor"; return true; }
        var reason = this.textAdvance.Status;
        if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi(reason);
        this.farmingRunStatus = reason;
        return false;
    }
    private void OnTextAdvanceTerritoryChanged(uint _)
    { this.textAdvance.Release(); this.textAdvanceFateKey = ""; }
    private bool RequireTextAdvanceForAutomation()
    {
        if (this.textAdvance.Available) return true;
        this.farmingRunStatus = this.textAdvance.Status + ". Install or enable TextAdvance on the Plugins page.";
        this.SetRouteActionStatus(this.farmingRunStatus, new Vector4(.95f, .5f, .4f, 1));
        return false;
    }
    internal bool AcquireFateTextAdvance(FateInteractionState interaction)
    {
        if (this.textAdvance.TryAcquire()) { this.textAdvanceFateKey = interaction.FateKey; return true; }
        var reason = this.textAdvance.Status;
        if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi(reason);
        this.farmingRunStatus = reason;
        this.SetRouteActionStatus(reason, new Vector4(.95f, .5f, .4f, 1));
        return false;
    }
    internal bool VerifyNpcTextAdvance()
    {
        if (!this.textAdvance.Armed && this.activeFateInteraction is { } active) return this.AcquireFateTextAdvance(active);
        if (this.textAdvance.VerifyReady()) return true;
        var reason = this.textAdvance.Status;
        if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi(reason);
        this.farmingRunStatus = reason;
        return false;
    }
    private void MaintainTextAdvanceScope()
    {
        if (this.configuration.EnableContinuousFateAutomation && !this.RequireTextAdvanceForAutomation())
        {
            var reason = this.farmingRunStatus;
            if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi(reason);
            this.farmingRunStatus = reason;
            return;
        }
        if (!this.textAdvance.Armed) return;
        if (this.activeFateInteraction is { NpcDialogue.Active: true } owned
            && owned.FateKey == this.textAdvanceFateKey) return;
        if (this.activeFateInteraction is { Behavior: FateBehaviorType.CollectionObjective } collection
            && collection.FateKey == this.textAdvanceFateKey) return;
        if (this.textAdvanceFateKey == "vendor" && this.farmingTripNpc is not null) return;
        var starterDialogueFinished = this.activeFateInteraction is { } active
            && active.Behavior != FateBehaviorType.CollectionObjective && active.WorldInteractionAttempts > 0
            && !this.HasVisibleNpcDialogue() && DateTime.UtcNow - active.LastActionUtc > TimeSpan.FromSeconds(2);
        if (TextAdvanceScopePolicy.ShouldRelease(this.textAdvance.Armed, this.HasVisibleNpcDialogue(), this.collectionDialogue.Active,
            this.activeFateInteraction?.FateKey == this.textAdvanceFateKey, starterDialogueFinished,
            this.textAdvanceFateKey == "vendor" && this.farmingTripNpc is not null))
        { this.textAdvance.Release(); this.textAdvanceFateKey = ""; }
    }
}
