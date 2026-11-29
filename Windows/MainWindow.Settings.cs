using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Data;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using iFate;
using iFate.Content;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Services.Combat.Backends;
using iFate.Services.Persistence;
using Lumina.Excel.Sheets;
using static iFate.Windows.FateDisplayHelpers;
using Telepo = FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo;

namespace iFate.Windows;

public sealed partial class MainWindow : Window, IDisposable
{
    private void DrawSettingsTab()
    {
        if (ImGui.BeginTabBar("iFateSettingsTabs"))
        {
            if (ImGui.BeginTabItem("General"))
            {
                this.DrawSettingsGeneralPane();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Farming run"))
            {
                this.DrawFarmingRunSettings();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Movement"))
            {
                this.DrawMovementSettings();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Opt-ins"))
            {
                this.DrawSettingsOptInsPane();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
    }

    private void DrawSettingsGeneralPane()
    {
        var modernWorkspace = this.configuration.UseModernWorkspace;
        if (ImGui.Checkbox("Use redesigned workspace", ref modernWorkspace)) { this.configuration.UseModernWorkspace = modernWorkspace; this.configuration.Save(); }
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Display");

        var showBanner = this.configuration.ShowZoneBanner;
        if (ImGui.Checkbox("Show zone banner", ref showBanner))
        {
            this.configuration.ShowZoneBanner = showBanner;
            this.configuration.Save();
        }

        var compactWindow = this.configuration.CompactWindow;
        if (ImGui.Checkbox("Use compact layout", ref compactWindow))
        {
            this.configuration.CompactWindow = compactWindow;
            this.configuration.Save();
        }

        var useControlPanelMode = this.configuration.UseControlPanelMode;
        if (ImGui.Checkbox("Use control panel mode", ref useControlPanelMode))
        {
            this.SetControlPanelMode(useControlPanelMode);
        }

        var showHud = this.configuration.ShowHudOverlay;
        if (ImGui.Checkbox("Show HUD overlay", ref showHud))
        {
            this.configuration.ShowHudOverlay = showHud;
            this.configuration.Save();
        }

        var enableDebug = this.configuration.EnableDebugDetails;
        this.DrawQuickViewSettings();
        if (ImGui.Checkbox("Enable debug details", ref enableDebug))
        {
            this.configuration.EnableDebugDetails = enableDebug;
            this.configuration.Save();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Tracking");

        var showZoneStats = this.configuration.ShowZoneStats;
        if (ImGui.Checkbox("Show zone stats", ref showZoneStats))
        {
            this.configuration.ShowZoneStats = showZoneStats;
            this.configuration.Save();
        }

        var enableSightingsInbox = this.configuration.EnableSightingsInbox;
        if (ImGui.Checkbox("Keep merged sightings inbox", ref enableSightingsInbox))
        {
            this.configuration.EnableSightingsInbox = enableSightingsInbox;
            this.configuration.Save();
        }

        var sightingLimit = Math.Clamp(this.configuration.SightingsInboxLimit, 12, 72);
        if (ImGui.SliderInt("Sightings inbox size", ref sightingLimit, 12, 72))
        {
            this.configuration.SightingsInboxLimit = Math.Clamp(sightingLimit, 12, 72);
            this.configuration.Save();
        }

        ImGui.BeginDisabled(this.configuration.SightingsInbox.Count == 0);
        if (ImGui.SmallButton("Clear sightings inbox"))
        {
            this.configuration.SightingsInbox.Clear();
            this.configuration.Save();
            this.ShowToast("Cleared the sightings inbox.", 2200, new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        ImGui.EndDisabled();
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Sightings inbox is the saved history surface for both local sightings and Sonar relay intel. Preparation relays now surface as early warnings so you can move before the live table catches up.");

        var copyPin = this.configuration.CopyPinToClipboardOnTrack;
        if (ImGui.Checkbox("Copy pin when tracking", ref copyPin))
        {
            this.configuration.CopyPinToClipboardOnTrack = copyPin;
            this.configuration.Save();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Auto-tracking");

        var autoTrack = this.configuration.AutoTrackFateCampaigns;
        if (ImGui.Checkbox("Auto-track visible FATE campaigns", ref autoTrack))
        {
            this.configuration.AutoTrackFateCampaigns = autoTrack;
            this.configuration.Save();
        }

        var autoApplyMapped = this.configuration.AutoApplyMappedCompletions;
        if (ImGui.Checkbox("Auto-apply ready completions", ref autoApplyMapped))
        {
            this.configuration.AutoApplyMappedCompletions = autoApplyMapped;
            this.configuration.Save();
        }

        var trackOnApply = this.configuration.AutoTrackOnApply;
        if (ImGui.Checkbox("Track campaign when applying completions", ref trackOnApply))
        {
            this.configuration.AutoTrackOnApply = trackOnApply;
            this.configuration.Save();
        }

        ImGui.Spacing();
        this.DrawManualMappingPanel();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Window greeting");
        if (ImGui.InputText("Greeting", ref this.greetingDraft, 120))
        {
            if (this.configuration is not null)
            {
                this.configuration.PreferredGreeting = this.greetingDraft;
                this.configuration.Save();
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Performance");

        var maxCores = Math.Max(1, Environment.ProcessorCount);
        var coreLimit = this.configuration?.ProcessorCoreLimit ?? 0;
        if (ImGui.SliderInt($"Processor cores to use (0=auto, max {maxCores})", ref coreLimit, 0, maxCores))
        {
            if (this.configuration is null) return;
            this.configuration.ProcessorCoreLimit = Math.Clamp(coreLimit, 0, maxCores);
            this.configuration.Save();
            try
            {
                this.ApplyProcessorCoreLimit();
            }
            catch (Exception ex)
            {
                this.ReportRuntimeWarning("Perf", "Failed to apply processor core limit.", ex);
            }
        }

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Self-audit");

        ImGui.TextWrapped("Self-audits run only when requested. Use /ifate audit or the Run self-audit button in Diagnostics.");
    }

    private void DrawSettingsOptInsPane()
    {
        ImGui.TextColored(new Vector4(0.92f, 0.42f, 0.42f, 1f), "Explicit opt-ins");
        ImGui.TextWrapped("These switches are optional and can trigger automation, network export, or behavior changes. Enable only after reviewing each disclaimer and reason below.");

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.92f, 0.42f, 0.42f, 1f), "Emergency controls");
        if (ImGui.Button("Disable all automation now"))
        {
            this.SetContinuousFateAutomationEnabled(false, "Emergency controls");
            this.configuration.EnableCombatMobility = false;
            this.configuration.EnableCombatAvoidance = false;
            this.configuration.Save();
            this.ShowToast("Disabled automation opt-ins.", 2200, new Vector4(0.84f, 0.35f, 0.35f, 1f));
        }
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Use this if automation behavior is no longer desired mid-session.");

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Tracking opt-ins");

        var enableSonarRelayIngestion = this.configuration.EnableSonarRelayIngestion;
        if (ImGui.Checkbox("Ingest Sonar fate relays from chat", ref enableSonarRelayIngestion))
        {
            this.configuration.EnableSonarRelayIngestion = enableSonarRelayIngestion;
            this.configuration.Save();
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Disclaimer: external relay text can be stale or noisy.");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Reason: use this when you want wider intel coverage than your local live table can provide.");

        var enablePreparationAlerts = this.configuration.EnablePreparationAlerts;
        if (ImGui.Checkbox("Toast Sonar preparation windows", ref enablePreparationAlerts))
        {
            this.configuration.EnablePreparationAlerts = enablePreparationAlerts;
            this.configuration.Save();
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Disclaimer: extra notifications may be distracting in busy zones.");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Reason: use this if you want early movement cues before live sightings become active.");

        var partyAware = this.configuration.EnablePartyAwareRouting;
        if (ImGui.Checkbox("Enable party-aware routing", ref partyAware))
        {
            this.configuration.EnablePartyAwareRouting = partyAware;
            this.configuration.Save();
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Disclaimer: routing can shift away from pure solo efficiency.");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Reason: use this when staying synced with party movement is more important than shortest solo travel.");

        this.DrawOptInAutomationSettings();
    }
}
