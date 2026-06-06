using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private ActivityJournalContext? currentActivityContext;

    internal void RecordManualActivity(string area, string action, string? detail = null, string? fateKey = null, string? fateName = null)
        => this.RecordActivity(ActivityJournalOrigin.Manual, area, action, detail, fateKey, fateName);

    private void RecordAutomatedActivity(string area, string action, string? detail = null, string? fateKey = null, string? fateName = null)
        => this.RecordActivity(ActivityJournalOrigin.Automated, area, action, detail, fateKey, fateName);

    private void RecordSystemActivity(string area, string action, string? detail = null, string? fateKey = null, string? fateName = null)
        => this.RecordActivity(ActivityJournalOrigin.System, area, action, detail, fateKey, fateName);

    internal void RecordActivity(ActivityJournalOrigin origin, string area, string action, string? detail = null, string? fateKey = null, string? fateName = null)
    {
        this.activityJournal.Record(
            origin,
            area,
            action,
            detail,
            string.IsNullOrWhiteSpace(fateKey) ? this.currentActivityContext?.FateKey : fateKey,
            string.IsNullOrWhiteSpace(fateName) ? this.currentActivityContext?.FateName : fateName);
    }

    internal IDisposable PushActivityContext(ActivityJournalOrigin origin, string area, string? fateKey = null, string? fateName = null)
    {
        var previous = this.currentActivityContext;
        this.currentActivityContext = new ActivityJournalContext(
            origin,
            area,
            fateKey ?? previous?.FateKey ?? string.Empty,
            fateName ?? previous?.FateName ?? string.Empty);
        return new ActivityContextScope(this, previous);
    }

    private ActivityJournalOrigin GetCurrentActivityOrigin()
    {
        if (this.currentActivityContext is not null)
        {
            return this.currentActivityContext.Origin;
        }

        return this.MovementAutomation.activeRoute is not null
            || this.MovementAutomation.activeRouteTeleport is not null
            || this.MovementAutomation.activeArrival is not null
            || this.activeFateInteraction is not null
            || this.pendingFateChainContinuation is not null
            || this.configuration.EnableContinuousFateAutomation
                ? ActivityJournalOrigin.Automated
                : ActivityJournalOrigin.System;
    }

    private string GetCurrentActivityArea(string fallbackArea)
        => !string.IsNullOrWhiteSpace(this.currentActivityContext?.Area)
            ? this.currentActivityContext!.Area
            : fallbackArea;

    private void RecordRouteStatusActivity(string message)
    {
        var fateKey = this.currentActivityContext?.FateKey
            ?? this.MovementAutomation.activeRoute?.FateKey
            ?? this.MovementAutomation.activeArrival?.FateKey
            ?? this.activeFateInteraction?.FateKey
            ?? this.pendingFateChainContinuation?.FateKey;
        var fateName = this.currentActivityContext?.FateName
            ?? this.MovementAutomation.activeRoute?.FateName
            ?? this.MovementAutomation.activeArrival?.FateName
            ?? this.activeFateInteraction?.FateName
            ?? this.pendingFateChainContinuation?.FateName;
        this.RecordActivity(this.GetCurrentActivityOrigin(), this.GetCurrentActivityArea("Route"), message, fateKey: fateKey, fateName: fateName);
    }

    internal void SelectTrackedFate(FateViewModel fate, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual, string area = "Tracking", string action = "Tracked live FATE", bool copyPin = true)
    {
        this.selectedFateKey = fate.Key;
        this.RecordActivity(origin, area, action, $"{fate.Name} in {fate.ZoneName}; distance={fate.Distance:0.0}, urgency={fate.UrgencyLabel}, type={fate.FateTypeLabel}.", fate.Key, fate.Name);
        if (copyPin && this.configuration.CopyPinToClipboardOnTrack)
        {
            var pin = BuildManualPinCode(fate);
            ImGui.SetClipboardText(pin);
            this.RecordActivity(origin, area, "Copied manual pin", pin, fate.Key, fate.Name);
        }
    }

    private void RecordSettingChange(string settingName, object? previousValue, object? nextValue, string area = "Settings")
        => this.RecordManualActivity(area, $"Changed {settingName}", $"{previousValue ?? "<null>"} -> {nextValue ?? "<null>"}");

    private sealed record ActivityJournalContext(ActivityJournalOrigin Origin, string Area, string FateKey, string FateName);

    private sealed class ActivityContextScope : IDisposable
    {
        private readonly MainWindow owner;
        private readonly ActivityJournalContext? previous;
        private bool disposed;

        public ActivityContextScope(MainWindow owner, ActivityJournalContext? previous)
        {
            this.owner = owner;
            this.previous = previous;
        }

        public void Dispose()
        {
            if (this.disposed)
            {
                return;
            }

            this.disposed = true;
            this.owner.currentActivityContext = this.previous;
        }
    }
}
