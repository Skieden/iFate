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
    private sealed record MapPreviewTextureCacheEntry(string Path, ISharedImmediateTexture Texture);
    private static readonly Regex SuspiciousScriptStyleFateName = new("^[A-Za-z_][A-Za-z0-9_]*\\s*\\(.*\\)$", RegexOptions.Compiled);

    private const double FateChainContinuationWindowSeconds = 10d;
    private const float FateChainContinuationRadius = 120f;
    internal static readonly TimeSpan PreparationSignalWindow = TimeSpan.FromSeconds(90);
    internal static readonly TimeSpan PreparationAlertCooldown = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan PostFateMountRetryInterval = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan PostFateMountTimeout = TimeSpan.FromSeconds(5);

    internal readonly Configuration configuration;
    private readonly CombatLearningStore combatLearningStore;
    private readonly IFateTable fateTable;
    internal readonly IClientState clientState;
    private readonly IPlayerState playerState;
    private readonly IPartyList partyList;
    internal readonly IObjectTable objectTable;
    internal readonly IDataManager dataManager;
    private readonly IAetheryteList aetheryteList;
    internal readonly IChatGui chatGui;
    internal readonly IGameGui gameGui;
    private readonly INamePlateGui namePlateGui;
    internal readonly ITargetManager targetManager;
    internal readonly IUnlockState unlockState;
    internal readonly ICondition condition;
    private readonly IGameInventory gameInventory;
    private readonly ICommandManager commandManager;
    private readonly IFramework framework;
    internal readonly IDalamudPluginInterface pluginInterface;
    internal readonly IPluginLog pluginLog;
    private readonly ITextureProvider textureProvider;
    private readonly ActivityJournal activityJournal;
    internal SelfAuditService? selfAuditService;
    private readonly BossModIpcClient bossModIpc;
    private readonly TextAdvanceIpcClient textAdvance;
    private readonly WrathComboIpcClient wrathComboIpc;
    private readonly RotationSolverIpcClient rotationSolverIpc;
    private readonly CombatBackendCompatibilityService combatBackendCompatibility;
    internal readonly CombatBackendPolicyService combatBackendPolicy;
    private readonly CombatActivationGateService combatActivationGate;
    private readonly CombatActivationBlockFormattingService combatActivationBlockFormatting;
    private readonly CombatActivationExecutionService combatActivationExecution;
    private readonly CombatStatusLogService combatStatusLog;
    private readonly CombatBackendStateApplyService combatBackendStateApply;
    private readonly AdaptiveCombatScoringService adaptiveCombatScoring;
    private readonly CombatCoordinatorService combatCoordinator;
    private readonly BossModCombatStartHandler bossModCombatStart;
    private readonly RotationSolverCombatStartHandler rotationSolverCombatStart;
    private readonly WrathComboCombatStartHandler wrathComboCombatStart;
    internal readonly NativeCombatStartHandler nativeCombatStart;
    internal readonly List<FateViewModel> visibleFates = [];
    // Automation candidates are every live FATE in the zone; list-view filters only change what is displayed.
    internal readonly List<FateViewModel> automationFates = [];
    private readonly List<FateViewModel> routeRecommendations = [];
    private readonly Dictionary<uint, MapPreviewTextureCacheEntry> mapPreviewTextureCache = [];
    private readonly Dictionary<string, IReadOnlyList<string>> fateNameTokenCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource backgroundLifetime = new();
    private readonly Dictionary<string, FateModuleResolution> stableFateModuleResolutionCache = new(StringComparer.Ordinal);
    private readonly string buildVersion;
    private string greetingDraft;
    private string? selectedFateKey;
    private string? routeActionStatus;
    private Vector4 routeActionStatusColor = new(0.68f, 0.68f, 0.74f, 1f);
    internal DateTime lastHistoryPersistUtc = DateTime.MinValue;
    private readonly Dictionary<string, FateViewModel> lastSeenFates = new();
    private readonly Dictionary<string, DateTime> liveFateFirstSeenUtc = new();
    private readonly Dictionary<string, FateProgressRegressionHold> fateProgressRegressionHolds = new(StringComparer.Ordinal);
    internal readonly Dictionary<string, DateTime> preparationAlertShownUtc = new(StringComparer.Ordinal);
    internal PendingFateChainState? pendingFateChainContinuation;
    internal PostFateMountState? pendingPostFateMount;
    private readonly ITeleportController teleportController;
    private readonly TeleportOrchestrator teleportOrchestrator;
    private readonly TeleportManager teleportManager;
    private DateTime loadedUtc = DateTime.UtcNow;
    private bool disposed;
    // Bulk apply undo snapshot for completion operations.
    private List<(FateZoneContentEntry Entry, int Previous)>? lastBulkApplySnapshot = null;
    private List<FateCompletionRecord>? lastBulkAppliedCompletionRecords = null;
    private DateTime lastBulkApplyUtc = DateTime.MinValue;
    private string? lastPendingCompletionWaitFingerprint;
    private DateTime lastPendingCompletionWaitUtc = DateTime.MinValue;
    private DateTime lastApplyDisabledLogUtc = DateTime.MinValue;
    private DateTime lastPendingCompletionDiagnosticsUtc = DateTime.MinValue;
    private static readonly TimeSpan PendingCompletionDiagnosticsCooldown = TimeSpan.FromSeconds(30);

    // Manual mapping UI state
    private string manualMappingFilter = string.Empty;
    private readonly Dictionary<string, string?> manualMappingSelections = new();


    internal MainWindow(MainWindowDependencies dependencies)
        : base("iFate###iFateMainWindow")
    {
        using var startup = new StartupCleanup(ex => dependencies.PluginLog.Warning(ex, "iFate window startup rollback failed."));
        startup.Add(this.backgroundLifetime.Dispose);
        this.configuration = dependencies.Configuration;
        this.continuousFateSessionArmed = this.configuration.EnableContinuousFateAutomation;
        this.combatLearningStore = dependencies.CombatLearningStore;
        this.fateTable = dependencies.FateTable;
        this.clientState = dependencies.ClientState;
        this.playerState = dependencies.PlayerState;
        this.objectTable = dependencies.ObjectTable;
        this.partyList = dependencies.PartyList;
        this.dataManager = dependencies.DataManager;
        this.aetheryteList = dependencies.AetheryteList;
        this.chatGui = dependencies.ChatGui;
        this.gameGui = dependencies.GameGui;
        this.namePlateGui = dependencies.NamePlateGui;
        this.targetManager = dependencies.TargetManager;
        this.unlockState = dependencies.UnlockState;
        this.condition = dependencies.Condition;
        this.gameInventory = dependencies.GameInventory;
        this.commandManager = dependencies.CommandManager;
        this.framework = dependencies.Framework;
        var pluginInterface = dependencies.PluginInterface;
        this.pluginInterface = pluginInterface;
        this.pluginLog = dependencies.PluginLog;
        this.textureProvider = dependencies.TextureProvider;
        this.diagnostics = dependencies.Diagnostics;
        this.activityJournal = dependencies.ActivityJournal;
        this.teleportController = dependencies.TeleportController ?? new TeleportController();
        this.teleportOrchestrator = new TeleportOrchestrator(this.teleportController);
        this.teleportManager = new TeleportManager(this.teleportOrchestrator);
        this.greetingDraft = this.configuration.PreferredGreeting;
        {
            var asmExec = Assembly.GetExecutingAssembly();
            var infoVer = asmExec.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(infoVer))
            {
                try
                {
                    var fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(asmExec.Location);
                    infoVer = !string.IsNullOrWhiteSpace(fv.ProductVersion) ? fv.ProductVersion : fv.FileVersion;
                }
                catch { }
            }

            this.buildVersion = string.IsNullOrWhiteSpace(infoVer)
                ? (asmExec.GetName().Version?.ToString(3) ?? "0.0.0")
                : infoVer.Split('+', 2)[0];
        }
        this.bossModIpc = new BossModIpcClient(pluginInterface, commandManager);
        this.textAdvance = new TextAdvanceIpcClient(pluginInterface);
        startup.Add(this.textAdvance.Dispose);
        this.clientState.TerritoryChanged += this.OnTextAdvanceTerritoryChanged;
        startup.Add(() => this.clientState.TerritoryChanged -= this.OnTextAdvanceTerritoryChanged);
        this.chocoboCompanion = new ChocoboCompanionService(dataManager, this.pluginLog);
        startup.Add(this.chocoboCompanion.Dispose);
        this.wrathComboIpc = new WrathComboIpcClient(pluginInterface);
        this.rotationSolverIpc = new RotationSolverIpcClient(pluginInterface, message => this.diagnostics.ReportWarning("RotationSolver IPC", message));
        startup.Add(this.rotationSolverIpc.Dispose);
        this.combatBackendCompatibility = new CombatBackendCompatibilityService(this.bossModIpc, this.wrathComboIpc, this.rotationSolverIpc);
        this.combatBackendPolicy = new CombatBackendPolicyService();
        this.combatActivationGate = new CombatActivationGateService();
        this.combatActivationBlockFormatting = new CombatActivationBlockFormattingService();
        this.combatActivationExecution = new CombatActivationExecutionService();
        this.combatStatusLog = new CombatStatusLogService();
        this.combatBackendStateApply = new CombatBackendStateApplyService();
        this.adaptiveCombatScoring = new AdaptiveCombatScoringService();
        this.combatCoordinator = new CombatCoordinatorService(
            new CombatSessionCoordinator(),
            new CombatConfiguredActivationPlannerService(),
            new AdaptiveCombatSelectionService());
        this.bossModCombatStart = new BossModCombatStartHandler(this.bossModIpc);
        this.rotationSolverCombatStart = new RotationSolverCombatStartHandler(this.rotationSolverIpc);
        this.wrathComboCombatStart = new WrathComboCombatStartHandler(this.wrathComboIpc);
        this.nativeCombatStart = new NativeCombatStartHandler(() => this.NativeCombat.GetCurrentNativeCombatProfile()?.Label);

        if (this.configuration.FarmingRun.ShowOnLogin && this.clientState.IsLoggedIn) this.IsOpen = true;
        this.chatGui.CheckMessageHandled += this.OnChatMessageHandled;
        startup.Add(() => this.chatGui.CheckMessageHandled -= this.OnChatMessageHandled);
        this.namePlateGui.OnPostDataUpdate += this.OnNamePlateDataUpdate;
        startup.Add(() => this.namePlateGui.OnPostDataUpdate -= this.OnNamePlateDataUpdate);

        try
        {
            // Apply configured processor core limit immediately at startup
            this.ApplyProcessorCoreLimit();
        }
        catch { }

        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(420, 360),
            MaximumSize = new Vector2(1700, 1300),
        };
        this.cliRequests = new FileRequestSignal(this.pluginInterface.ConfigDirectory.FullName, "control-request.json");
        startup.Add(this.cliRequests.Dispose);
        startup.Commit();
    }

    public void BindSelfAuditService(SelfAuditService service)
    {
        this.selfAuditService = service;
    }

    public void Dispose()
    {
        if (this.disposed)
        {
            return;
        }

        this.disposed = true;
        // Detach entry points before cleanup; a failing provider must not leave a
        // disposed window receiving framework, nameplate or chat callbacks.
        this.framework.Update -= this.OnFrameworkUpdate;
        this.namePlateGui.OnPostDataUpdate -= this.OnNamePlateDataUpdate;
        this.chatGui.CheckMessageHandled -= this.OnChatMessageHandled;
        this.clientState.TerritoryChanged -= this.OnTextAdvanceTerritoryChanged;
        if (this.farmingRanks is not null) this.farmingRanks.Changed -= this.OnZoneRankChanged;
        this.cliRequests.Dispose();
        void Clean(System.Action cleanup)
        {
            try { cleanup(); }
            catch (Exception ex)
            {
                try { this.pluginLog.Warning(ex, "iFate window cleanup failed; continuing remaining cleanup."); }
                catch { /* Continue releasing resources when logging is unavailable. */ }
            }
        }
        Clean(this.textAdvance.Dispose);
        Clean(this.StopInventoryMaintenance);
        Clean(this.ReleaseFarmingListeners);
        Clean(this.StopTransitRetaliation);
        Clean(this.chocoboCompanion.Dispose);
        Clean(this.backgroundLifetime.Cancel);
        Clean(this.ReleaseFarmingStrategies);
        Clean(this.ReleaseBossModDamageStrategies);
        Clean(this.ReleaseViperDashStrategy);
        Clean(this.ReleaseFateObstacleMap);

        if (this.activeFateInteraction is { } interaction && this.combatCoordinator.HasAnyActiveBackend(this.BuildCombatSessionSnapshot(interaction)))
        {
            Clean(() => this.StopAnyCombatSession(interaction, null, clearInteraction: false));
        }

        Clean(() => this.StopOccultAssistance("Plugin unloaded."));
        Clean(() => this.timelineFeed?.Dispose());
        Clean(this.rotationSolverIpc.Dispose);
        this.mapPreviewTextureCache.Clear();
        Clean(() => this.automationServices?.MovementAutomation.Dispose());
    }

    public override void Draw()
    {
        this.compactLayoutOverflows.Clear();
        // Defensive: Skip draw if critical dependencies are not ready
        if (this.configuration is null || this.clientState is null || this.playerState is null)
        {
            return;
        }

        try
        {

            this.ObserveWindowInteraction();
            this.DragFarmingWindow();
            var uiFrameStopwatch = Stopwatch.StartNew();
            var uiPhases = new List<UiPhaseTiming>(12);

            var hasLiveData = this.clientState.IsLoggedIn && this.playerState.IsLoaded;
            var hasVisibleFates = hasLiveData && this.visibleFates.Count > 0;
            var selectedFate = hasVisibleFates ? this.GetSelectedFate() : null;
            var diagnosticSummary = this.diagnostics is null
                ? default(RuntimeDiagnosticSummary)
                : this.diagnostics.GetSummary();

            this.ApplyWindowModeLayout();
            if (this.configuration.UseModernWorkspace && !this.configuration.UseControlPanelMode)
            {
                this.RecordUiPhase(uiPhases, "DrawModernWorkspace", () => this.DrawModernWorkspace(hasLiveData, hasVisibleFates, selectedFate));
                this.DrawToastOverlay();
                uiFrameStopwatch.Stop(); this.ReportSlowUiFrame(uiPhases, uiFrameStopwatch.Elapsed.TotalMilliseconds);
                return;
            }

            if (this.configuration.UseControlPanelMode)
            {
                this.RecordUiPhase(uiPhases, "DrawControlPanel", () => this.DrawControlPanel(selectedFate));
                this.RecordUiPhase(uiPhases, "DrawToastOverlay", () =>
                {
                    try { this.DrawToastOverlay(); } catch (Exception ex) { this.ReportRuntimeWarning("UI", "DrawToastOverlay failed.", ex); }
                });

                uiFrameStopwatch.Stop();
                this.ReportSlowUiFrame(uiPhases, uiFrameStopwatch.Elapsed.TotalMilliseconds);
                return;
            }

            // Top toolbar and quick filters provide prominent, easy-to-reach actions and toggles
            this.RecordUiPhase(uiPhases, "DrawTopToolbar", () =>
            {
                try { this.DrawTopToolbar(selectedFate); } catch (Exception ex) { this.ReportRuntimeError("UI", "DrawTopToolbar failed.", ex); }
            });
            this.RecordUiPhase(uiPhases, "DrawQuickFilterRow", () =>
            {
                try { this.DrawQuickFilterRow(); } catch (Exception ex) { this.ReportRuntimeError("UI", "DrawQuickFilterRow failed.", ex); }
            });

            this.RecordUiPhase(uiPhases, "DrawStatusBar", this.DrawStatusBar);
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "IPC preferences");

            var enableDynamic = this.configuration?.EnableIpcDynamicPreferenceUpdates ?? true;
            if (ImGui.Checkbox("Enable dynamic IPC preference updates (ipc_preferences.json)", ref enableDynamic))
            {
                if (this.configuration is not null)
                {
                    this.configuration.EnableIpcDynamicPreferenceUpdates = enableDynamic;
                    this.configuration.Save();
                }
            }

            var probeW = this.configuration?.IpcPreferenceWeightProbe ?? 60;
            if (ImGui.SliderInt("IPC probe weight", ref probeW, 0, 100))
            {
                if (this.configuration is not null)
                {
                    this.configuration.IpcPreferenceWeightProbe = probeW;
                    this.configuration.Save();
                }
            }

            if (ImGui.SmallButton("Write ipc_preferences.json"))
            {
                try
                {
                    var cfgDir = this.pluginInterface.ConfigDirectory.FullName;
                    var prefs = new { ProbeWeight = this.configuration?.IpcPreferenceWeightProbe ?? 60, EnableDynamic = this.configuration?.EnableIpcDynamicPreferenceUpdates ?? true };
                    var txt = System.Text.Json.JsonSerializer.Serialize(prefs, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                    System.IO.File.WriteAllText(System.IO.Path.Combine(cfgDir, "ipc_preferences.json"), txt);
                    this.ShowToast("Wrote ipc_preferences.json to config directory.", 2200, new Vector4(0.2f, 0.6f, 1f, 1f));
                }
                catch (Exception ex)
                {
                    this.ReportRuntimeError("IPCPrefs", "Failed to write ipc_preferences.json", ex);
                }
            }

            if (ImGui.BeginTabBar("iFateTopTabs"))
            {
                if (ImGui.BeginTabItem("Dashboard"))
                {
                    this.RecordUiPhase(uiPhases, "DrawDashboardTab", () => this.DrawDashboardTab(hasLiveData, hasVisibleFates, selectedFate));
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Intel"))
                {
                    this.RecordUiPhase(uiPhases, "DrawIntelTab", this.DrawIntelTab);
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Route Planner"))
                {
                    this.RecordUiPhase(uiPhases, "DrawRoutePlannerTab", this.DrawRoutePlannerTab);
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Content Catalog"))
                {
                    this.RecordUiPhase(uiPhases, "DrawContentCatalogSummary", this.DrawContentCatalogSummary);
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Settings"))
                {
                    this.RecordUiPhase(uiPhases, "DrawSettingsTab", this.DrawSettingsTab);
                    ImGui.EndTabItem();
                }

                var diagnosticsTabLabel = diagnosticSummary.ErrorCount > 0 || diagnosticSummary.WarningCount > 0
                    ? $"Diagnostics ({diagnosticSummary.ErrorCount + diagnosticSummary.WarningCount})"
                    : "Diagnostics";
                if (ImGui.BeginTabItem(diagnosticsTabLabel))
                {
                    this.RecordUiPhase(uiPhases, "DrawDiagnosticsTab", this.DrawDiagnosticsTab);
                    ImGui.EndTabItem();
                }

                ImGui.EndTabBar();

                // Draw toast overlay for transient notifications
                this.RecordUiPhase(uiPhases, "DrawToastOverlay", () =>
                {
                    try { this.DrawToastOverlay(); } catch (Exception ex) { this.ReportRuntimeWarning("UI", "DrawToastOverlay failed.", ex); }
                });
            }

            uiFrameStopwatch.Stop();
            this.ReportSlowUiFrame(uiPhases, uiFrameStopwatch.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            this.ReportRuntimeError("UI", "Draw method failed unexpectedly.", ex);
        }
    }

    private bool UseCompactLayout(float widthThreshold)
    {
        var availableWidth = ImGui.GetContentRegionAvail().X;
        if (availableWidth <= 1f)
        {
            availableWidth = ImGui.GetWindowSize().X;
        }

        return this.configuration.CompactWindow || availableWidth <= widthThreshold;
    }

    private bool BeginCollapsiblePanel(string childId, string title, Vector2 size, bool bordered = true, bool defaultOpen = true)
    {
        var flags = ImGuiTreeNodeFlags.SpanAvailWidth;
        if (defaultOpen)
        {
            flags |= ImGuiTreeNodeFlags.DefaultOpen;
        }

        if (!ImGui.CollapsingHeader($"{title}##{childId}.Header", flags))
        {
            return false;
        }

        ImGui.BeginChild(childId, size, bordered);
        return true;
    }

    private static void EndCollapsiblePanel()
        => ImGui.EndChild();

    private void DrawDashboardTab(bool hasLiveData, bool hasVisibleFates, FateViewModel? selectedFate)
    {
        this.DrawDashboardSummary(hasLiveData, hasVisibleFates, selectedFate);
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        this.DrawLiveTrackerTab(hasLiveData, hasVisibleFates, selectedFate);
    }

    internal HudOverlaySnapshot GetHudOverlaySnapshot()
    {
        var hasLiveData = this.clientState.IsLoggedIn && this.playerState.IsLoaded;
        var selectedFate = hasLiveData && this.visibleFates.Count > 0 ? this.GetSelectedFate() : null;
        return this.AddQuickViewData(new HudOverlaySnapshot(
            FateCount: this.visibleFates.Count,
            HasLiveData: hasLiveData,
            IsRouteActive: this.MovementAutomation.activeRoute is not null,
            IsCombatActive: this.activeFateInteraction is not null,
            FocusedFateName: selectedFate?.Name,
            FocusedFateDistance: selectedFate?.Distance ?? 0f,
            ShowHud: this.configuration.ShowHudOverlay));
    }

    private void DrawDashboardSummary(bool hasLiveData, bool hasVisibleFates, FateViewModel? selectedFate)
    {
        if (!hasLiveData)
        {
            return;
        }

        var routeActive = this.MovementAutomation.activeRoute is not null;
        var combatActive = this.activeFateInteraction is not null;

        if (ImGui.BeginTable("iFateDashboardSummary", 5, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("FATEs", ImGuiTableColumnFlags.WidthFixed, 80f);
            ImGui.TableSetupColumn("Route", ImGuiTableColumnFlags.WidthFixed, 80f);
            ImGui.TableSetupColumn("Combat", ImGuiTableColumnFlags.WidthFixed, 80f);
            ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, 120f);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            var fateColor = hasVisibleFates ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.68f, 0.68f, 0.74f, 1f);
            ImGui.TextColored(fateColor, $"{this.visibleFates.Count} FATEs");

            ImGui.TableNextColumn();
            var routeColor = routeActive ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.68f, 0.68f, 0.74f, 1f);
            ImGui.TextColored(routeColor, routeActive ? "Routing" : "Idle");

            ImGui.TableNextColumn();
            var combatColor = combatActive ? new Vector4(0.95f, 0.42f, 0.42f, 1f) : new Vector4(0.68f, 0.68f, 0.74f, 1f);
            ImGui.TextColored(combatColor, combatActive ? "Engaged" : "Standby");

            ImGui.TableNextColumn();
            if (selectedFate is not null)
            {
                ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), $"Focused: {selectedFate.Name}");
                if (selectedFate.Distance > 0f)
                {
                    ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{selectedFate.Distance:F0}y away");
                }
            }

            ImGui.TableNextColumn();
            if (ImGui.Button("HUD", new Vector2(-1f, 0f)))
            {
                this.configuration.ShowHudOverlay = !this.configuration.ShowHudOverlay;
                this.configuration.Save();
            }

            ImGui.EndTable();
        }
    }

    private void ApplyProcessorCoreLimit()
    {
        try
        {
            var target = this.configuration.ProcessorCoreLimit <= 0 ? 0 : Math.Max(1, this.configuration.ProcessorCoreLimit);
            // 0 means auto / no limiter
            ConcurrencyLimiter.SetLimit(target);
            var msg = target <= 0 ? $"Processor concurrency: auto ({Environment.ProcessorCount} logical)" : $"Processor concurrency limit: {target}";
            this.ShowToast(msg, 1800, new Vector4(0.2f, 0.6f, 1f, 1f));
        }
        catch (Exception ex)
        {
            this.ReportRuntimeWarning("Perf", "ApplyProcessorCoreLimit failed.", ex);
        }
    }

    internal void Run(System.Action action)
    {
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                var cancellation = this.backgroundLifetime.Token;
                using var _ = await ConcurrencyLimiter.AcquireAsync(cancellation);
                if (!cancellation.IsCancellationRequested) action();
            }
            catch (OperationCanceledException) when (this.backgroundLifetime.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (this.backgroundLifetime.IsCancellationRequested) return;
                this.ReportRuntimeWarning("Background", "Background worker action failed.", ex);
            }
        });
    }

}













































