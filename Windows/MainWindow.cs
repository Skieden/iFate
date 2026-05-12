using System.Numerics;
using System.Reflection;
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
using Telepo = FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo;
using iFate.Content;
using iFate.Services;
using iFate;
using Lumina.Excel.Sheets;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Net.Http;
using System.Threading;
using iFate.Services.Combat;
using iFate.Services.Combat.Backends;
using iFate.Services.Persistence;

namespace iFate.Windows;

public sealed partial class MainWindow : Window, IDisposable
{
    private sealed record MapPreviewTextureCacheEntry(string Path, ISharedImmediateTexture Texture);
    private static readonly Regex SuspiciousScriptStyleFateName = new("^[A-Za-z_][A-Za-z0-9_]*\\s*\\(.*\\)$", RegexOptions.Compiled);

    private static readonly HashSet<string> BossFateNameOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        "A Beast among Men",
        "Calm a Chameleon",
        "Draconian Measures",
    };

    private static readonly string[] BossNameHints =
    [
        "boss", "king", "queen", "lord", "lady", "chief", "alpha", "prime", "proto", "behemoth", "wyrm", "dragon", "emperor", "empress"
    ];
    private const double FateChainContinuationWindowSeconds = 30d;
    private const float FateChainContinuationRadius = 120f;
    private static readonly TimeSpan PreparationSignalWindow = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan PreparationAlertCooldown = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan PostFateMountRetryInterval = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan PostFateMountTimeout = TimeSpan.FromSeconds(10);

    private readonly Configuration configuration;
    private readonly CombatLearningStore combatLearningStore;
    private readonly CombatTelemetryStore combatTelemetryStore;
    private readonly IFateTable fateTable;
    private readonly IClientState clientState;
    private readonly IPlayerState playerState;
    private readonly IPartyList partyList;
    private readonly IObjectTable objectTable;
    private readonly IDataManager dataManager;
    private readonly IAetheryteList aetheryteList;
    private readonly IChatGui chatGui;
    private readonly IGameGui gameGui;
    private readonly INamePlateGui namePlateGui;
    private readonly ITargetManager targetManager;
    private readonly IUnlockState unlockState;
    private readonly ICondition condition;
    private readonly IGameInventory gameInventory;
    private readonly ICommandManager commandManager;
    private readonly IFramework framework;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IPluginLog pluginLog;
    private readonly ITextureProvider textureProvider;
    private readonly ActivityJournal activityJournal;
    private readonly SecureConfigurationService secureConfiguration;
    private SelfAuditService? selfAuditService;
    private readonly BossModIpcClient bossModIpc;
    private readonly WrathComboIpcClient wrathComboIpc;
    private readonly RotationSolverIpcClient rotationSolverIpc;
    private readonly CombatBackendCompatibilityService combatBackendCompatibility;
    private readonly CombatBackendPolicyService combatBackendPolicy;
    private readonly CombatActivationGateService combatActivationGate;
    private readonly CombatActivationBlockFormattingService combatActivationBlockFormatting;
    private readonly CombatActivationExecutionService combatActivationExecution;
    private readonly CombatStatusLogService combatStatusLog;
    private readonly CombatBackendStateApplyService combatBackendStateApply;
    private readonly CombatTelemetryDetailService combatTelemetryDetail;
    private readonly AdaptiveCombatScoringService adaptiveCombatScoring;
    private readonly CombatIpcTelemetryService combatTelemetry;
    private readonly CombatCoordinatorService combatCoordinator;
    private readonly BossModCombatStartHandler bossModCombatStart;
    private readonly RotationSolverCombatStartHandler rotationSolverCombatStart;
    private readonly WrathComboCombatStartHandler wrathComboCombatStart;
    private readonly NativeCombatStartHandler nativeCombatStart;
    private readonly List<FateViewModel> visibleFates = [];
    private readonly List<FateViewModel> routeRecommendations = [];
    private readonly Dictionary<uint, MapPreviewTextureCacheEntry> mapPreviewTextureCache = new();
    private readonly Dictionary<string, IReadOnlyList<string>> fateNameTokenCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FateModuleResolution> stableFateModuleResolutionCache = new(StringComparer.Ordinal);
    private readonly string buildVersion;
    private string greetingDraft;
    private string? selectedFateKey;
    private string? routeActionStatus;
    private Vector4 routeActionStatusColor = new(0.68f, 0.68f, 0.74f, 1f);
    private DateTime lastHistoryPersistUtc = DateTime.MinValue;
    private readonly Dictionary<string, FateViewModel> lastSeenFates = new();
    private readonly Dictionary<string, DateTime> liveFateFirstSeenUtc = new();
    private readonly Dictionary<string, DateTime> preparationAlertShownUtc = new(StringComparer.Ordinal);
    private PendingFateChainState? pendingFateChainContinuation;
    private PostFateMountState? pendingPostFateMount;
    private ManualTeleportState? activeManualTeleport;
    private readonly ITeleportController teleportController;
    private readonly TeleportOrchestrator teleportOrchestrator;
    private readonly TeleportManager teleportManager;
    // Chat log scanning for fate completions
    private readonly Dictionary<string, long> chatFileOffsets = new(StringComparer.OrdinalIgnoreCase);
    private DateTime lastChatScanUtc = DateTime.MinValue;
    private List<Regex>? fateCompletionRegex;
    private bool disposed;
    private readonly TimeSpan ChatScanInterval = TimeSpan.FromSeconds(5);
    // Bulk apply undo snapshot for completion operations.
    private List<(FateZoneContentEntry Entry, int Previous)>? lastBulkApplySnapshot = null;
    private List<FateCompletionRecord>? lastBulkAppliedCompletionRecords = null;
    private DateTime lastBulkApplyUtc = DateTime.MinValue;
    private string? lastPendingCompletionWaitFingerprint;
    private DateTime lastPendingCompletionWaitUtc = DateTime.MinValue;

    // Toast notification state
    private string? toastMessage = null;
    private DateTime toastExpirationUtc = DateTime.MinValue;
    private Vector4 toastColor = new(0.2f, 0.6f, 1f, 1f);
    // Manual mapping UI state
    private string manualMappingFilter = string.Empty;
    private readonly Dictionary<string, string?> manualMappingSelections = new();


    internal MainWindow(
        Configuration configuration,
        CombatLearningStore combatLearningStore,
        CombatTelemetryStore combatTelemetryStore,
        IFateTable fateTable,
        IClientState clientState,
        IPlayerState playerState,
        IObjectTable objectTable,
        IPartyList partyList,
        IDataManager dataManager,
        IAetheryteList aetheryteList,
        IChatGui chatGui,
        IGameGui gameGui,
        INamePlateGui namePlateGui,
        ITargetManager targetManager,
        IUnlockState unlockState,
        ICondition condition,
        IGameInventory gameInventory,
        ICommandManager commandManager,
        IFramework framework,
        IDalamudPluginInterface pluginInterface,
        IPluginLog pluginLog,
        ITextureProvider textureProvider,
        RuntimeDiagnostics diagnostics,
        ActivityJournal activityJournal,
        ITeleportController? teleportController = null)
        : base("iFate###iFateMainWindow")
    {
        this.configuration = configuration;
        this.combatLearningStore = combatLearningStore;
        this.combatTelemetryStore = combatTelemetryStore;
        this.fateTable = fateTable;
        this.clientState = clientState;
        this.playerState = playerState;
        this.objectTable = objectTable;
        this.partyList = partyList;
        this.dataManager = dataManager;
        this.aetheryteList = aetheryteList;
        this.chatGui = chatGui;
        this.gameGui = gameGui;
        this.namePlateGui = namePlateGui;
        this.targetManager = targetManager;
        this.unlockState = unlockState;
        this.condition = condition;
        this.gameInventory = gameInventory;
        this.commandManager = commandManager;
        this.framework = framework;
        this.pluginInterface = pluginInterface;
        this.textureProvider = textureProvider;
        this.pluginLog = pluginLog;
        this.secureConfiguration = new SecureConfigurationService();
        try { this.LoadBundledMapFallbacks(); } catch { }
        this.diagnostics = diagnostics;
        this.activityJournal = activityJournal;
        this.teleportController = teleportController ?? new TeleportController();
        this.teleportOrchestrator = new TeleportOrchestrator(this.teleportController);
        this.teleportManager = new TeleportManager(this.teleportOrchestrator);
        this.greetingDraft = configuration.PreferredGreeting;
        this.presenceTelemetryEndpointDraft = configuration.PresenceTelemetryEndpoint;
        this.presenceTelemetrySharedSecretDraft = this.secureConfiguration.Unprotect(configuration.EncryptedPresenceTelemetrySharedSecret);
        this.sightingsTelemetrySharedSecretDraft = this.secureConfiguration.Unprotect(configuration.EncryptedSightingsTelemetrySharedSecret);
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
        this.bossModIpc = new BossModIpcClient(pluginInterface);
        this.wrathComboIpc = new WrathComboIpcClient(pluginInterface);
        this.rotationSolverIpc = new RotationSolverIpcClient(pluginInterface);
        this.combatBackendCompatibility = new CombatBackendCompatibilityService(this.bossModIpc, this.wrathComboIpc, this.rotationSolverIpc);
        this.combatBackendPolicy = new CombatBackendPolicyService();
        this.combatActivationGate = new CombatActivationGateService();
        this.combatActivationBlockFormatting = new CombatActivationBlockFormattingService();
        this.combatActivationExecution = new CombatActivationExecutionService();
        this.combatStatusLog = new CombatStatusLogService();
        this.combatBackendStateApply = new CombatBackendStateApplyService();
        this.combatTelemetryDetail = new CombatTelemetryDetailService();
        this.adaptiveCombatScoring = new AdaptiveCombatScoringService();
        this.combatTelemetry = new CombatIpcTelemetryService(this.combatTelemetryStore.ConfigDirectory);
        this.combatCoordinator = new CombatCoordinatorService(
            new CombatSessionCoordinator(),
            new CombatConfiguredActivationPlannerService(),
            new AdaptiveCombatSelectionService());
        this.bossModCombatStart = new BossModCombatStartHandler(this.bossModIpc);
        this.rotationSolverCombatStart = new RotationSolverCombatStartHandler(this.rotationSolverIpc);
        this.wrathComboCombatStart = new WrathComboCombatStartHandler(this.wrathComboIpc);
        this.nativeCombatStart = new NativeCombatStartHandler(() => this.GetCurrentNativeCombatProfile()?.Label);
        this.movementIpc = new MovementIpc(new DefaultIpcProvider(pluginInterface), new DefaultPluginLogAdapter(pluginLog));
        try { iFate.Services.TelepoAdapter.BindToRuntime(); } catch { }
        this.chatGui.CheckMessageHandled += this.OnChatMessageHandled;
        this.framework.Update += this.OnFrameworkUpdate;
        this.namePlateGui.OnPostDataUpdate += this.OnNamePlateDataUpdate;

        try
        {
            // Apply configured processor core limit immediately at startup
            this.ApplyProcessorCoreLimit();
        }
        catch { }

        try
        {
            // Auto-populate progress key -> item id mappings for known campaigns
            this.PopulateProgressKeyItemMappingsFromDataManager();
        }
        catch { }

        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(640, 460),
            MaximumSize = new Vector2(1700, 1300),
        };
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

        if (this.activeFateInteraction is { } interaction && this.combatCoordinator.HasAnyActiveBackend(this.BuildCombatSessionSnapshot(interaction)))
        {
            this.StopAnyCombatSession(interaction, null, clearInteraction: false);
        }

        this.framework.Update -= this.OnFrameworkUpdate;
        this.namePlateGui.OnPostDataUpdate -= this.OnNamePlateDataUpdate;
        this.chatGui.CheckMessageHandled -= this.OnChatMessageHandled;
        this.mapPreviewTextureCache.Clear();
        this.DisposeMovementController();
    }

    public override void Draw()
    {
        // Defensive: Skip draw if critical dependencies are not ready
        if (this.configuration is null || this.clientState is null || this.playerState is null)
        {
            return;
        }

        try
        {
            var uiFrameStopwatch = Stopwatch.StartNew();
            var uiPhases = new List<UiPhaseTiming>(12);

            this.TickRuntimeForCurrentUiFrame(uiPhases);

            var hasLiveData = this.clientState.IsLoggedIn && this.playerState.IsLoaded;
            var hasVisibleFates = hasLiveData && this.visibleFates.Count > 0;
            var selectedFate = hasVisibleFates ? this.GetSelectedFate() : null;
            var diagnosticSummary = this.diagnostics is null
                ? default(RuntimeDiagnosticSummary)
                : this.diagnostics.GetSummary();

            this.ApplyWindowModeLayout();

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

            var telemW = this.configuration?.IpcPreferenceWeightTelemetry ?? 40;
            if (ImGui.SliderInt("IPC telemetry weight", ref telemW, 0, 100))
            {
                if (this.configuration is not null)
                {
                    this.configuration.IpcPreferenceWeightTelemetry = telemW;
                    this.configuration.Save();
                }
            }

            if (ImGui.SmallButton("Write ipc_preferences.json"))
            {
                try
                {
                    var cfgDir = this.pluginInterface.ConfigDirectory.FullName;
                    var prefs = new { ProbeWeight = this.configuration?.IpcPreferenceWeightProbe ?? 60, TelemetryWeight = this.configuration?.IpcPreferenceWeightTelemetry ?? 40, EnableDynamic = this.configuration?.EnableIpcDynamicPreferenceUpdates ?? true };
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
                if (ImGui.BeginTabItem("Live Tracker"))
                {
                    this.RecordUiPhase(uiPhases, "DrawLiveTrackerTab", () => this.DrawLiveTrackerTab(hasLiveData, hasVisibleFates, selectedFate));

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

                if (ImGui.BeginTabItem("Controls"))
                {
                    this.RecordUiPhase(uiPhases, "DrawControlsTab", () =>
                    {
                        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Live tracker filters are pinned above the tabs now, so Controls only keeps the longer-lived settings.");
                        ImGui.Spacing();
                        ImGui.Separator();
                        ImGui.Spacing();
                        this.DrawSettings();
                    });
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Opt-ins"))
                {
                    this.RecordUiPhase(uiPhases, "DrawOptInSettings", this.DrawOptInSettings);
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

    private void DrawLiveTrackerTab(bool hasLiveData, bool hasVisibleFates, FateViewModel? selectedFate)
    {
        if (!hasLiveData)
        {
            ImGui.TextWrapped("Log into a character to let iFate read live FATE data.");
            return;
        }

        if (!hasVisibleFates)
        {
            var activeFilters = new List<string>(3);
            if (this.configuration.ShowOnlyBonusFates)
            {
                activeFilters.Add("Bonus only");
            }

            if (this.configuration.ShowOnlyLikelyBossFates)
            {
                activeFilters.Add("Likely boss only");
            }

            if (this.configuration.ShowOnlyFarmPriority)
            {
                activeFilters.Add("Shared / farm lane only");
            }

            if (activeFilters.Count > 0)
            {
                ImGui.TextWrapped($"No active FATEs match the current filters in this territory. Active filters: {string.Join(", ", activeFilters)}.");
                if (ImGui.Button("Reset live-tracker filters"))
                {
                    this.configuration.ShowOnlyBonusFates = false;
                    this.configuration.ShowOnlyLikelyBossFates = false;
                    this.configuration.ShowOnlyFarmPriority = false;
                    this.configuration.Save();
                }
            }
            else
            {
                ImGui.TextWrapped("No active FATEs match your current filters in this territory right now.");
            }

            return;
        }

        var useSplitLayout = selectedFate is not null && !this.UseCompactLayout(1260f);
        if (useSplitLayout && ImGui.BeginTable("iFateLiveTrackerLayout", 2, ImGuiTableFlags.SizingStretchProp))
        {
            var availableWidth = Math.Max(760f, ImGui.GetContentRegionAvail().X);
            ImGui.TableSetupColumn("Focus", ImGuiTableColumnFlags.WidthFixed, Math.Clamp(availableWidth * 0.42f, 400f, 520f));
            ImGui.TableSetupColumn("Tracker", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            ImGui.BeginChild("iFateLiveTrackerFocusPane", new Vector2(0f, 0f), false);
            this.DrawGuidancePanel(selectedFate!);
            ImGui.Spacing();
            this.DrawAutomationStageBoard();
            ImGui.Spacing();
            this.DrawRouteBoard(selectedFate);
            ImGui.EndChild();

            ImGui.TableSetColumnIndex(1);
            this.DrawFateTable();
            ImGui.EndTable();
            return;
        }

        if (selectedFate is not null)
        {
            this.DrawGuidancePanel(selectedFate);
            ImGui.Spacing();
            this.DrawRouteBoard(selectedFate);
            ImGui.Spacing();

            if (this.UseCompactLayout(920f))
            {
                this.DrawAutomationStageBoard();
                ImGui.Spacing();
            }
        }

        this.DrawFateTable();
    }

    private void DrawIntelTab()
    {
        if (!ImGui.BeginTabBar("iFateIntelTabs"))
        {
            return;
        }

        if (ImGui.BeginTabItem("Planning"))
        {
            this.DrawPlanningTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Route Planner"))
        {
            this.DrawRoutePlannerTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Sightings"))
        {
            this.DrawSightingsTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private void TriggerBulkApplyFromToolbar()
    {
        if (this.configuration.DisableApplyFeature)
        {
            this.RecordManualActivity("Completions", "Bulk apply requested", "Bulk apply is disabled by configuration.");
            this.pluginLog?.Information("Bulk apply requested but disabled by configuration.");
            try { this.ShowToast("Apply feature is disabled.", 3000, new Vector4(0.9f, 0.55f, 0.2f, 1f)); } catch { }
            return;
        }

        var pending = this.configuration.FateCompletions.Where(completion => !completion.Applied).ToList();
        if (pending.Count == 0)
        {
            this.RecordManualActivity("Completions", "Bulk apply requested", "No ready completions were available to apply.");
            this.pluginLog?.Information("No ready completions to apply.");
        }
        else
        {
            this.ApplyAllPendingCompletions(this.configuration.AutoTrackOnApply, ActivityJournalOrigin.Manual);
        }
    }

    private void DrawTopToolbarActions(FateViewModel? selectedFate, bool compactToolbar)
    {
        var nearestAetheryte = selectedFate is null ? null : this.GetNearestAetheryteHint(selectedFate);

        if (compactToolbar)
        {
            if (ImGui.BeginTable("iFateTopToolbarActionsCompact", 5, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(selectedFate is null);
                if (ImGui.Button("Map", new Vector2(-1f, 0f)) && selectedFate is not null)
                {
                    this.OpenFateOnMap(selectedFate);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(selectedFate is null || nearestAetheryte is null);
                if (ImGui.Button("TP", new Vector2(-1f, 0f)) && nearestAetheryte is not null)
                {
                    this.TeleportToNearestAetheryte(nearestAetheryte);
                }
                ImGui.EndDisabled();
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(nearestAetheryte is null
                        ? "No unlocked main aetheryte was found for this territory."
                        : $"Teleport to {nearestAetheryte.Name} for {nearestAetheryte.GilCost} gil.");
                }

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(selectedFate is null);
                if (ImGui.Button("Route", new Vector2(-1f, 0f)) && selectedFate is not null)
                {
                    this.StartRouteToFate(selectedFate);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                if (this.DrawStopButton("Stop", new Vector2(-1f, 0f)))
                {
                    this.StopRouteFromUi();
                }

                ImGui.TableNextColumn();
                if (ImGui.Button("Apply", new Vector2(-1f, 0f)))
                {
                    this.TriggerBulkApplyFromToolbar();
                }

                ImGui.EndTable();
            }

            var compactTrackOnApply = this.configuration.AutoTrackOnApply;
            if (ImGui.Checkbox("Track completions on apply", ref compactTrackOnApply))
            {
                this.configuration.AutoTrackOnApply = compactTrackOnApply;
                this.configuration.Save();
            }

            if (selectedFate is not null)
            {
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Focused: {selectedFate.Name}");
            }

            return;
        }

        ImGui.BeginGroup();
        var buttonSize = new Vector2(78f, 28f);

        ImGui.PushID("TopActions");
        ImGui.BeginDisabled(selectedFate is null);
        if (ImGui.Button("Map", buttonSize) && selectedFate is not null)
        {
            this.OpenFateOnMap(selectedFate);
        }
        ImGui.SameLine();

        ImGui.EndDisabled();
        ImGui.BeginDisabled(selectedFate is null || nearestAetheryte is null);
        if (ImGui.Button("TP", buttonSize) && nearestAetheryte is not null)
        {
            this.TeleportToNearestAetheryte(nearestAetheryte);
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(nearestAetheryte is null
                ? "No unlocked main aetheryte was found for this territory."
                : $"Teleport to {nearestAetheryte.Name} for {nearestAetheryte.GilCost} gil.");
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        ImGui.BeginDisabled(selectedFate is null);

        if (ImGui.Button("Route", buttonSize) && selectedFate is not null)
        {
            this.StartRouteToFate(selectedFate);
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        if (this.DrawStopButton("Stop", buttonSize))
        {
            this.StopRouteFromUi();
        }
        ImGui.SameLine();

        if (ImGui.Button("Apply Mapped", new Vector2(120f, 28f)))
        {
            this.TriggerBulkApplyFromToolbar();
        }

        ImGui.SameLine();
        var wideTrackOnApply = this.configuration.AutoTrackOnApply;
        if (ImGui.Checkbox("Track", ref wideTrackOnApply))
        {
            this.configuration.AutoTrackOnApply = wideTrackOnApply;
            this.configuration.Save();
        }

        ImGui.PopID();
        ImGui.EndGroup();
    }

    private void DrawStatusBar()
    {
        var territory = this.clientState.TerritoryType;
        var instance = this.clientState.Instance;
        var partySize = this.GetPartySize();
        var diagnosticSummary = this.diagnostics.GetSummary();
        var compactStatus = this.UseCompactLayout(1040f);
        var statusHeight = compactStatus ? 82f : (this.configuration.CompactWindow ? 96f : 120f);

        if (!this.BeginCollapsiblePanel("iFateStatus", "Session status", new Vector2(0f, statusHeight)))
        {
            return;
        }

        ImGui.TextUnformatted(this.playerState.CharacterName.Length > 0 ? this.playerState.CharacterName : "Adventurer");
        var completed = this.configuration.FateCompletions?.Count ?? 0;
        if (!compactStatus)
        {
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"World {this.playerState.CurrentWorld.RowId}");
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            compactStatus
                ? $"World {this.playerState.CurrentWorld.RowId}  |  T{territory}  |  I{instance}"
                : $"Territory {territory}  |  Instance {instance}  |  Matching FATEs {this.visibleFates.Count}  |  Party {partySize}");
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            compactStatus
                ? $"FATEs {this.visibleFates.Count}  |  Party {partySize}  |  Completed {completed}"
                : $"Completed FATEs {completed}");

        if (this.configuration.ShowZoneBanner)
        {
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), this.configuration.EnablePartyAwareRouting
                ? "Priority scoring is using your live position, recent territory memory, and current party size."
                : "Priority scoring is using your live position and recent territory memory.");
        }

        if (diagnosticSummary.TotalCount == 0)
        {
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), "Diagnostics clean for this session.");
        }
        else
        {
            var summaryColor = diagnosticSummary.ErrorCount > 0
                ? GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity.Error)
                : GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity.Warning);
            ImGui.TextColored(summaryColor, $"Diagnostics {diagnosticSummary.ErrorCount} error(s)  |  {diagnosticSummary.WarningCount} warning(s)  |  {diagnosticSummary.InfoCount} info");
            var latestStatus = this.BuildDiagnosticStatusLine(diagnosticSummary);
            if (!string.IsNullOrWhiteSpace(latestStatus))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), latestStatus);
            }
        }

        EndCollapsiblePanel();
    }

    private void DrawOptInSettings()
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
        this.DrawPresenceTelemetrySettings();
    }

    private void DrawTopToolbar(FateViewModel? selectedFate)
    {
        var compactToolbar = this.UseCompactLayout(1080f);
        var toolbarHeight = compactToolbar ? 126f : 82f;
        if (!this.BeginCollapsiblePanel("iFateTopToolbar", "Quick actions", new Vector2(0f, toolbarHeight), bordered: false))
        {
            return;
        }

        if (!compactToolbar && ImGui.BeginTable("iFateTopToolbarTable", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), this.configuration.PreferredGreeting);
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Build {this.buildVersion}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Live FATE activity in your current zone - quick actions below.");
            this.DrawTopToolbarUtilityButtons(compactToolbar: false);

            ImGui.TableSetColumnIndex(1);
            this.DrawTopToolbarActions(selectedFate, compactToolbar: false);
            ImGui.EndTable();
            EndCollapsiblePanel();
            return;
        }

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), this.configuration.PreferredGreeting);
        ImGui.SameLine();
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Build {this.buildVersion}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Focused route actions and bulk progress tools.");
        this.DrawTopToolbarUtilityButtons(compactToolbar: true);
        ImGui.Spacing();
        this.DrawTopToolbarActions(selectedFate, compactToolbar: true);
        EndCollapsiblePanel();
    }

    private void DrawTopToolbarUtilityButtons(bool compactToolbar)
    {
        this.DrawWindowModeToggleButton(fullWidth: compactToolbar);
    }

    // Compact quick-filter row for easier access to common filters
    private void DrawQuickFilterRow()
    {
        var filterColumns = this.UseCompactLayout(960f) ? 3 : 5;
        var filterHeight = filterColumns <= 3 ? 72f : 48f;
        if (!this.BeginCollapsiblePanel("iFateQuickFilters", "Live filters", new Vector2(0f, filterHeight), bordered: false))
        {
            return;
        }

        if (ImGui.BeginTable("iFateQuickFiltersGrid", filterColumns, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            var bonusOnly = this.configuration.ShowOnlyBonusFates;
            if (ImGui.Checkbox("Bonus", ref bonusOnly))
            {
                this.configuration.ShowOnlyBonusFates = bonusOnly;
                this.configuration.Save();
            }

            ImGui.TableNextColumn();
            var bossOnly = this.configuration.ShowOnlyLikelyBossFates;
            if (ImGui.Checkbox("Boss", ref bossOnly))
            {
                this.configuration.ShowOnlyLikelyBossFates = bossOnly;
                this.configuration.Save();
            }

            ImGui.TableNextColumn();
            var farmOnly = this.configuration.ShowOnlyFarmPriority;
            if (ImGui.Checkbox("Farm", ref farmOnly))
            {
                this.configuration.ShowOnlyFarmPriority = farmOnly;
                this.configuration.Save();
            }

            ImGui.TableNextColumn();
            var preferFarmPriority = this.configuration.PreferFarmPrioritySorting;
            if (ImGui.Checkbox("Prioritize", ref preferFarmPriority))
            {
                this.configuration.PreferFarmPrioritySorting = preferFarmPriority;
                this.configuration.Save();
            }

            ImGui.TableNextColumn();
            if (ImGui.SmallButton("Reset"))
            {
                this.configuration.ShowOnlyBonusFates = false;
                this.configuration.ShowOnlyLikelyBossFates = false;
                this.configuration.ShowOnlyFarmPriority = false;
                this.configuration.PreferFarmPrioritySorting = false;
                this.configuration.Save();
            }

            ImGui.EndTable();
        }

        EndCollapsiblePanel();
    }

    private void DrawSettings()
    {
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

        var enableDebug = this.configuration.EnableDebugDetails;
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

        // Manual mapping panel (help map ambiguous detected completions)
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

        this.DrawMovementSettings();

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

        var enablePeriodic = this.configuration?.EnablePeriodicSelfAudit ?? false;
        if (ImGui.Checkbox("Enable periodic self-audit", ref enablePeriodic))
        {
            if (this.configuration is not null)
            {
                this.configuration.EnablePeriodicSelfAudit = enablePeriodic;
                this.configuration.Save();
            }

            if (this.selfAuditService is not null)
            {
                if (enablePeriodic)
                {
                    this.selfAuditService.StartPeriodicAudit(TimeSpan.FromMinutes(Math.Max(1, this.configuration?.SelfAuditIntervalMinutes ?? 10)));
                }
                else
                {
                    this.selfAuditService.StopPeriodicAudit();
                }
            }
        }

        var interval = Math.Max(1, this.configuration?.SelfAuditIntervalMinutes ?? 10);
        if (ImGui.SliderInt("Self-audit interval (minutes)", ref interval, 1, 1440))
        {
            if (this.configuration is not null)
            {
                this.configuration.SelfAuditIntervalMinutes = interval;
                this.configuration.Save();
            }

            if (this.selfAuditService is not null && (this.configuration?.EnablePeriodicSelfAudit ?? false))
            {
                this.selfAuditService.StopPeriodicAudit();
                this.selfAuditService.StartPeriodicAudit(TimeSpan.FromMinutes(interval));
            }
        }

        ImGui.Spacing();
        if (this.selfAuditService is null)
        {
            ImGui.BeginDisabled(true);
            ImGui.SmallButton("Run self-audit now");
            ImGui.EndDisabled();
        }
        else
        {
            if (ImGui.SmallButton("Run self-audit now"))
            {
                try
                {
                    var path = this.selfAuditService.RunAudit();
                    if (path is string p && !string.IsNullOrWhiteSpace(p))
                    {
                        ImGui.SetClipboardText(p!);
                        this.ShowToast("Self-audit written and path copied to clipboard.", 3000, new Vector4(0.2f, 0.6f, 1f, 1f));
                        try { this.activityJournal!.Record(ActivityJournalOrigin.Manual, "SelfAudit", "Manual audit run (UI)", p); } catch { }
                    }
                    else
                    {
                        this.ShowToast("Self-audit failed (see diagnostics).", 3000, new Vector4(0.84f, 0.35f, 0.35f, 1f));
                    }
                }
                catch (Exception ex)
                {
                    this.ReportRuntimeError("SelfAudit", "RunAudit failed.", ex);
                }
            }
        }
    }

    private void DrawGuidancePanel(FateViewModel fate)
    {
        var guidanceHeight = this.configuration.CompactWindow ? 126f : 150f;
        if (!this.BeginCollapsiblePanel("iFateGuidance", "Focused FATE briefing", new Vector2(0f, guidanceHeight)))
        {
            return;
        }

        ImGui.TextColored(fate.UrgencyColor, fate.UrgencyLabel);
        ImGui.SameLine();
        ImGui.TextUnformatted(fate.Name);
        ImGui.SameLine(0f, 8f);
        ImGui.TextColored(GetFateTypeColor(fate.Behavior), $"[{fate.FateTypeLabel}]");

        if (!string.IsNullOrEmpty(fate.ZoneName))
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), fate.ZoneName);
        }

        ImGui.TextWrapped(BuildRouteSummary(fate));
        ImGui.TextWrapped(BuildEngageSummary(fate));

        var tags = BuildTagLine(fate);
        if (!string.IsNullOrEmpty(tags))
        {
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), tags);
        }

        if (this.configuration.EnableDebugDetails)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Priority {fate.PriorityScore}  |  Distance {fate.Distance:0}y  |  Remaining {fate.TimeRemainingSeconds}s");
        }

        EndCollapsiblePanel();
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

    private void Run(System.Action action)
    {
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                using var _ = await ConcurrencyLimiter.AcquireAsync();
                action();
            }
            catch (Exception ex)
            {
                this.ReportRuntimeWarning("Background", "Background worker action failed.", ex);
            }
        });
    }

    private void DrawManualMappingPanel()
    {
        if (!this.BeginCollapsiblePanel("iFateManualMapping", "Manual mapping (pending completions)", new Vector2(0f, 220f)))
        {
            return;
        }

        var pending = this.configuration.FateCompletions.Where(c => !c.Applied).ToList();
        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), $"Pending completions: {pending.Count}");

        if (pending.Count == 0)
        {
            ImGui.TextUnformatted("No pending completions.");
            EndCollapsiblePanel();
            return;
        }

        if (ImGui.InputText("Filter entries", ref this.manualMappingFilter, 128))
        {
            // no-op; keep filter live
        }

        ImGui.BeginChild("ManualMappingList", new Vector2(0f, 140f), true);
        var entries = FateContentCatalog.AllEntries();

        for (var i = 0; i < pending.Count; ++i)
        {
            var rec = pending[i];
            ImGui.PushID(i);
            ImGui.TextUnformatted(rec.Name);
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"(T{rec.TerritoryTypeRowId})");

            ImGui.SameLine();
            if (ImGui.SmallButton("Map"))
            {
                ImGui.OpenPopup($"map_popup_{i}");
            }

            if (ImGui.BeginPopup($"map_popup_{i}"))
            {
                ImGui.TextUnformatted("Select a matching catalog entry:\n");
                ImGui.Separator();

                var localFilter = this.manualMappingFilter ?? string.Empty;
                var matches = string.IsNullOrWhiteSpace(localFilter)
                    ? entries
                    : entries.Where(e => e.Title.Contains(localFilter, StringComparison.OrdinalIgnoreCase) || e.ZoneName.Contains(localFilter, StringComparison.OrdinalIgnoreCase)).ToArray();

                // show top matches (limit to 60 to avoid huge lists)
                var shown = 0;
                foreach (var entry in matches)
                {
                    var selected = this.manualMappingSelections.TryGetValue(rec.Key, out var pk) && pk == entry.ProgressKey;
                    if (ImGui.Selectable($"{entry.Title}  —  {entry.ZoneName}", selected))
                    {
                        this.manualMappingSelections[rec.Key] = entry.ProgressKey;
                    }

                    if (++shown >= 60) break;
                }

                ImGui.Separator();
                ImGui.BeginDisabled(!this.manualMappingSelections.TryGetValue(rec.Key, out var selKey) || string.IsNullOrEmpty(selKey));
                if (ImGui.Button("Apply mapping"))
                {
                    var chosen = entries.FirstOrDefault(e => string.Equals(e.ProgressKey, selKey, StringComparison.Ordinal));
                    if (chosen is not null)
                    {
                        this.ApplyDetectedCompletionToEntry(rec, chosen, this.configuration.AutoTrackOnApply);
                        ImGui.CloseCurrentPopup();
                    }
                }
                ImGui.EndDisabled();

                if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }

            ImGui.PopID();
        }

        ImGui.EndChild();
        EndCollapsiblePanel();
    }

    private void DrawRouteBoard(FateViewModel? selectedFate)
    {
        var compactBoard = this.UseCompactLayout(1120f);
        var height = compactBoard
            ? (this.configuration.CompactWindow ? 248f : 292f)
            : (this.configuration.CompactWindow ? 280f : 330f);
        if (!this.BeginCollapsiblePanel("iFateRouteBoard", "Tracked FATE dossier", new Vector2(0f, height)))
        {
            return;
        }

        if (selectedFate is not null)
        {
            var nearestAetheryte = this.GetNearestAetheryteHint(selectedFate);
            var fateModule = this.ResolveFateModule(selectedFate);
            var arrivalAutomationSummary = this.BuildArrivalAutomationSummary();
            ImGui.TextColored(selectedFate.UrgencyColor, selectedFate.Name);
            ImGui.SameLine(0f, 8f);
            ImGui.TextColored(GetFateTypeColor(selectedFate.Behavior), $"[{selectedFate.FateTypeLabel}]");
            if (!compactBoard)
            {
                ImGui.SameLine(0f, 12f);
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Build {this.buildVersion}  |  {selectedFate.ZoneName}");
            }
            else
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{selectedFate.ZoneName}  |  Build {this.buildVersion}");
            }
            ImGui.Spacing();

            if (!compactBoard && ImGui.BeginTable("iFateDossierTable", 2, ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn("Sketch", ImGuiTableColumnFlags.WidthFixed, this.configuration.CompactWindow ? 250f : 300f);
                ImGui.TableSetupColumn("Intel", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableNextRow();

                ImGui.TableSetColumnIndex(0);
                this.DrawTacticalSketch(selectedFate);

                ImGui.TableSetColumnIndex(1);
                this.DrawSelectedFateIntelPane(selectedFate, nearestAetheryte, fateModule, arrivalAutomationSummary, this.configuration.CompactWindow ? 178f : 214f);

                ImGui.EndTable();
            }
            else
            {
                this.DrawTacticalSketch(selectedFate);
                ImGui.Spacing();
                this.DrawSelectedFateIntelPane(selectedFate, nearestAetheryte, fateModule, arrivalAutomationSummary, this.configuration.CompactWindow ? 156f : 188f);
            }

            if (!string.IsNullOrWhiteSpace(this.routeActionStatus))
            {
                ImGui.TextColored(this.routeActionStatusColor, this.routeActionStatus);
            }

            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Utility actions");
            var actionColumns = compactBoard ? 3 : 6;
            if (ImGui.BeginTable("iFateRouteActions", actionColumns, compactBoard ? ImGuiTableFlags.SizingStretchSame : ImGuiTableFlags.SizingFixedFit))
            {
                ImGui.TableNextRow();
                var compactButtonSize = new Vector2(-1f, 0f);
                var regularButtonSize = new Vector2(68f, 0f);

                ImGui.TableNextColumn();
                if (ImGui.Button("Map", compactBoard ? compactButtonSize : regularButtonSize))
                {
                    this.OpenFateOnMap(selectedFate);
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Open the tracked FATE on the in-game map.");

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(nearestAetheryte is null);
                if (ImGui.Button("TP", compactBoard ? compactButtonSize : new Vector2(52f, 0f)) && nearestAetheryte is not null)
                {
                    this.TeleportToNearestAetheryte(nearestAetheryte);
                }
                ImGui.EndDisabled();
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(nearestAetheryte is null
                        ? "No unlocked main aetheryte was found for this territory."
                        : $"Teleport to {nearestAetheryte.Name} for {nearestAetheryte.GilCost} gil.");
                }

                ImGui.TableNextColumn();
                if (ImGui.Button("Route", compactBoard ? compactButtonSize : regularButtonSize))
                {
                    this.StartRouteToFate(selectedFate);
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Start GBR-style movement to the tracked FATE; auto-route will teleport first when that is the better path.");

                ImGui.TableNextColumn();
                if (ImGui.Button("Share", compactBoard ? compactButtonSize : new Vector2(64f, 0f)))
                {
                    this.ShareFateToChat(selectedFate, includeNearestAetheryte: true);
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Share the FATE map link and nearest aetheryte hint to chat.");

                ImGui.TableNextColumn();
                if (this.DrawStopButton("Stop", compactBoard ? compactButtonSize : regularButtonSize))
                {
                    this.StopRouteFromUi();
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Stop the current vnavmesh route.");

                ImGui.TableNextColumn();
                if (ImGui.Button("Copy Pin", compactBoard ? compactButtonSize : new Vector2(78f, 0f)))
                {
                    ImGui.SetClipboardText(BuildManualPinCode(selectedFate));
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Copy the manual pin for the tracked FATE.");

                ImGui.EndTable();
            }
        }
        else
        {
            ImGui.TextWrapped("Track a FATE to open the tactical dossier here.");
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Best next 3");

        if (this.routeRecommendations.Count == 0)
        {
            ImGui.TextWrapped("No route recommendations available in this territory right now.");
        }
        else
        {
            for (var i = 0; i < this.routeRecommendations.Count; i++)
            {
                var fate = this.routeRecommendations[i];
                ImGui.TextColored(fate.UrgencyColor, $"{i + 1}. {fate.Name}");
                ImGui.SameLine(0f, 8f);
                ImGui.TextColored(GetFateTypeColor(fate.Behavior), $"[{fate.FateTypeLabel}]");
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{fate.DistanceLabel}  |  {fate.TimeRemainingLabel}  |  {BuildShortReason(fate)}");
            }
        }

        EndCollapsiblePanel();
    }

    private void DrawSelectedFateIntelPane(FateViewModel selectedFate, AetheryteRouteHint? nearestAetheryte, FateModuleResolution fateModule, string arrivalAutomationSummary, float paneHeight)
    {
        if (!this.BeginCollapsiblePanel("iFateIntelPane", "Field intel", new Vector2(0f, paneHeight)))
        {
            return;
        }

        ImGui.TextWrapped(BuildRouteSummary(selectedFate));
        ImGui.TextWrapped(BuildEngageSummary(selectedFate));
        ImGui.Spacing();
        ImGui.Text($"Level: {selectedFate.LevelText}");
        ImGui.Text($"Signal: {selectedFate.UrgencyLabel}");
        ImGui.Text($"Progress: {selectedFate.ProgressLabel}");
        ImGui.Text($"Time left: {selectedFate.TimeRemainingLabel}");
        ImGui.Text($"Distance: {selectedFate.DistanceLabel}");
        ImGui.Text($"Status: {selectedFate.StateLabel}");

        var target = this.targetManager.Target;
        if (target is Dalamud.Game.ClientState.Objects.Types.IBattleChara battleTarget)
        {
            var hpPercent = battleTarget.MaxHp > 0 ? (float)battleTarget.CurrentHp / battleTarget.MaxHp * 100f : 0f;
            ImGui.Text($"Target HP: {hpPercent:F1}%% ({battleTarget.Name}: {battleTarget.CurrentHp:N0} / {battleTarget.MaxHp:N0})");
        }
        else if (target is not null)
        {
            ImGui.Text($"Target: {target.Name}");
        }

        ImGui.Text($"Bonus: {(selectedFate.HasBonus ? "Yes" : "No")}");
        ImGui.Text($"Farm lane: {(selectedFate.IsFarmPriority ? "Ready" : "Low")}");
        ImGui.Text($"FATE module: {fateModule.DisplayName}");
        ImGui.TextWrapped(fateModule.Hints.Summary);
        ImGui.TextWrapped(this.BuildFateCombatLearningSummary(selectedFate.Key, selectedFate.Name, selectedFate.TerritoryTypeRowId));
        ImGui.TextWrapped(arrivalAutomationSummary);
        if (nearestAetheryte is not null)
        {
            ImGui.Text($"Nearest aetheryte: {nearestAetheryte.Name}");
            ImGui.SameLine(0f, 8f);
            if (ImGui.SmallButton("TP##FieldIntel"))
            {
                this.TeleportToNearestAetheryte(nearestAetheryte);
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"Teleport to {nearestAetheryte.Name} for {nearestAetheryte.GilCost} gil.");
            }
            ImGui.Text($"Teleport cost: {nearestAetheryte.GilCost} gil  |  {nearestAetheryte.WorldDistance:0}y from the FATE");
        }
        else
        {
            ImGui.Text("Nearest aetheryte: no unlocked match found");
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), BuildManualPinCode(selectedFate));
        EndCollapsiblePanel();
    }

    private void DrawTacticalSketch(FateViewModel fate)
    {
        var paneHeight = this.configuration.CompactWindow ? 178f : 214f;
        if (!this.BeginCollapsiblePanel("iFateSketchPane", "Map preview", new Vector2(0f, paneHeight)))
        {
            return;
        }

        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(MathF.Max(160f, ImGui.GetContentRegionAvail().X), paneHeight - 12f);
        var bottomRight = origin + size;
        var panelFill = ImGui.GetColorU32(new Vector4(0.18f, 0.17f, 0.16f, 0.96f));
        var fill = ImGui.GetColorU32(new Vector4(0.56f, 0.50f, 0.33f, 0.94f));
        var border = ImGui.GetColorU32(new Vector4(0.24f, 0.19f, 0.10f, 1f));
        var grid = ImGui.GetColorU32(new Vector4(0.33f, 0.28f, 0.15f, 0.42f));
        var marker = ImGui.GetColorU32(new Vector4(0.82f, 0.21f, 0.29f, 1f));
        var labelColor = ImGui.GetColorU32(new Vector4(0.92f, 0.90f, 0.84f, 0.94f));

        drawList.AddRectFilled(origin, bottomRight, panelFill, 10f);
        drawList.AddRect(origin, bottomRight, border, 10f, ImDrawFlags.None, 2f);

        var previewMin = origin + new Vector2(14f, 14f);
        var previewMax = bottomRight - new Vector2(14f, 14f);
        var left = previewMin.X;
        var right = previewMax.X;
        var top = previewMin.Y;
        var bottom = previewMax.Y;

        var hasMap = this.TryBuildMapLink(fate, out var mapId, out var mapCoordinates, out _);
        var imageMin = previewMin;
        var imageMax = previewMax;
        var drewRealMap = hasMap
            && this.TryDrawGameMapBackground(fate.TerritoryTypeRowId, mapId, drawList, previewMin, previewMax, out imageMin, out imageMax);

        if (drewRealMap)
        {
            left = imageMin.X;
            right = imageMax.X;
            top = imageMin.Y;
            bottom = imageMax.Y;
            drawList.AddRectFilled(imageMin, imageMax, ImGui.GetColorU32(new Vector4(0.04f, 0.06f, 0.08f, 0.12f)));
            drawList.AddRect(imageMin, imageMax, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.16f)), 6f);
        }
        else
        {
            drawList.AddRectFilled(previewMin, previewMax, fill, 8f);

            for (var i = 1; i < 5; i++)
            {
                var x = left + ((right - left) / 5f) * i;
                var y = top + ((bottom - top) / 5f) * i;
                drawList.AddLine(new Vector2(x, top), new Vector2(x, bottom), grid, 1f);
                drawList.AddLine(new Vector2(left, y), new Vector2(right, y), grid, 1f);
            }
        }

        var normalizedX = hasMap ? Math.Clamp(mapCoordinates.X / 42f, 0.08f, 0.92f) : 0.5f;
        var normalizedY = hasMap ? Math.Clamp(mapCoordinates.Y / 42f, 0.08f, 0.92f) : 0.5f;
        var markerPos = new Vector2(
            left + ((right - left) * normalizedX),
            top + ((bottom - top) * normalizedY));

        // Draw Player Marker if available
        if (this.objectTable.LocalPlayer is { } localPlayer && localPlayer.CurrentWorld.RowId == this.playerState.CurrentWorld.RowId)
        {
            var playerHasMap = this.TryBuildMapLink(this.clientState.TerritoryType, localPlayer.Position, out _, out var playerMapCoords, out _);
            if (playerHasMap)
            {
                var normPX = Math.Clamp(playerMapCoords.X / 42f, 0.08f, 0.92f);
                var normPY = Math.Clamp(playerMapCoords.Y / 42f, 0.08f, 0.92f);
                var pPos = new Vector2(left + ((right - left) * normPX), top + ((bottom - top) * normPY));
                drawList.AddCircleFilled(pPos, 4f, ImGui.GetColorU32(new Vector4(0.40f, 0.60f, 0.95f, 1f)));
                drawList.AddCircle(pPos, 6f, ImGui.GetColorU32(new Vector4(0.9f, 0.9f, 1f, 0.8f)), 0, 1.5f);
            }
        }

        // Draw FATE Completion Arc
        var progressRadius = 14f;
        var startAngle = -MathF.PI / 2f;
        var endAngle = startAngle + (fate.ProgressRatio * MathF.PI * 2f);
        drawList.PathArcTo(markerPos, progressRadius, startAngle, endAngle);
        drawList.PathStroke(ImGui.GetColorU32(new Vector4(0.97f, 0.87f, 0.63f, 0.95f)), ImDrawFlags.None, 3f);

        drawList.AddCircleFilled(markerPos, 7f, marker);
        drawList.AddCircle(markerPos, 11f, ImGui.GetColorU32(new Vector4(0.97f, 0.87f, 0.63f, 0.95f)), 0, 2f);
        drawList.AddText(new Vector2(previewMin.X, previewMin.Y - 4f), labelColor, drewRealMap ? "Game map" : "Field sketch");
        drawList.AddText(new Vector2(previewMin.X, previewMax.Y - 18f), labelColor, fate.ZoneName);

        ImGui.Dummy(size);
        EndCollapsiblePanel();
    }

    private bool TryDrawGameMapBackground(uint territoryTypeRowId, uint mapId, ImDrawListPtr drawList, Vector2 previewMin, Vector2 previewMax, out Vector2 imageMin, out Vector2 imageMax)
    {
        imageMin = previewMin;
        imageMax = previewMax;

        if (!this.TryGetGameMapTextureWrap(territoryTypeRowId, mapId, out var textureWrap))
        {
            return false;
        }

        var previewSize = previewMax - previewMin;
        if (previewSize.X <= 1f || previewSize.Y <= 1f)
        {
            return false;
        }

        var textureWidth = MathF.Max(1f, textureWrap.Width);
        var textureHeight = MathF.Max(1f, textureWrap.Height);
        var scale = MathF.Min(previewSize.X / textureWidth, previewSize.Y / textureHeight);
        if (scale <= 0f || float.IsNaN(scale) || float.IsInfinity(scale))
        {
            return false;
        }

        var imageSize = new Vector2(textureWidth * scale, textureHeight * scale);
        imageMin = previewMin + ((previewSize - imageSize) * 0.5f);
        imageMax = imageMin + imageSize;

        drawList.AddRectFilled(previewMin, previewMax, ImGui.GetColorU32(new Vector4(0.10f, 0.11f, 0.13f, 0.96f)), 8f);
        drawList.AddImage(textureWrap.Handle, imageMin, imageMax, Vector2.Zero, Vector2.One);
        return true;
    }

    private bool TryGetGameMapTextureWrap(uint territoryTypeRowId, uint mapId, out IDalamudTextureWrap textureWrap)
    {
        textureWrap = default!;

        if (!this.TryGetGameMapTexturePath(territoryTypeRowId, mapId, out var texturePath))
        {
            return false;
        }

        if (!this.mapPreviewTextureCache.TryGetValue(mapId, out var cachedEntry)
            || !string.Equals(cachedEntry.Path, texturePath, StringComparison.Ordinal))
        {
            cachedEntry = new MapPreviewTextureCacheEntry(texturePath, this.textureProvider.GetFromGame(texturePath));
            this.mapPreviewTextureCache[mapId] = cachedEntry;
        }

        if (!cachedEntry.Texture.TryGetWrap(out var resolvedTextureWrap, out _) || resolvedTextureWrap is null)
        {
            return false;
        }

        textureWrap = resolvedTextureWrap;
        return true;
    }

    private bool TryGetGameMapTexturePath(uint territoryTypeRowId, uint mapId, out string texturePath)
    {
        if (this.TryGetAgentMapTexturePath(territoryTypeRowId, mapId, out texturePath))
        {
            return true;
        }

        if (this.mapPreviewTextureCache.TryGetValue(mapId, out var cachedEntry)
            && !string.IsNullOrWhiteSpace(cachedEntry.Path))
        {
            texturePath = cachedEntry.Path;
            return true;
        }

        // Fallback: look for external bundled images under Content/MapFallbacks
        try
        {
            var exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(exeDir))
            {
                var fallbackDir = Path.Combine(exeDir, "Content", "MapFallbacks");
                if (Directory.Exists(fallbackDir))
                {
                    var candidates = Directory.GetFiles(fallbackDir, $"{territoryTypeRowId}_{mapId}.*");
                    if (candidates.Length > 0)
                    {
                        texturePath = candidates[0];
                        return true;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            try { this.pluginLog?.Warning("Map fallback loader error: {0}", ex.Message); } catch { }
        }

        texturePath = string.Empty;
        return false;
    }

    private unsafe bool TryGetAgentMapTexturePath(uint territoryTypeRowId, uint mapId, out string texturePath)
    {
        texturePath = string.Empty;

        var agentMap = AgentMap.Instance();
        if (agentMap == null)
        {
            return false;
        }

        if (agentMap->CurrentMapId == mapId && agentMap->CurrentTerritoryId == territoryTypeRowId)
        {
            texturePath = agentMap->CurrentMapBgPath.ToString()?.Trim() ?? string.Empty;
        }
        else if (agentMap->SelectedMapId == mapId && agentMap->SelectedTerritoryId == territoryTypeRowId)
        {
            texturePath = agentMap->SelectedMapBgPath.ToString()?.Trim() ?? string.Empty;
        }

        return !string.IsNullOrWhiteSpace(texturePath);
    }

    private void LoadBundledMapFallbacks()
    {
        try
        {
            var exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
            if (string.IsNullOrEmpty(exeDir)) return;
            var fallbackDir = Path.Combine(exeDir, "Content", "MapFallbacks");
            if (!Directory.Exists(fallbackDir)) return;

            foreach (var file in Directory.EnumerateFiles(fallbackDir))
            {
                try
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var parts = name.Split('_');
                    if (parts.Length < 2) continue;
                    // assume final token is mapId
                    if (!uint.TryParse(parts[^1], out var mapId)) continue;

                    var texture = this.textureProvider.GetFromGame(file);
                    var entry = new MapPreviewTextureCacheEntry(file, texture);
                    this.mapPreviewTextureCache[mapId] = entry;
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            try { this.pluginLog?.Warning("LoadBundledMapFallbacks failed: {0}", ex.Message); } catch { }
        }
    }

    private string contentSearchQuery = string.Empty;

    private void DrawContentCatalogSummary()
    {
        ImGui.TextWrapped("Permanent FATE progression currently tracked by iFate. Time-limited crossover events are intentionally left out so the planner stays reliable.");
        ImGui.Spacing();

        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextWithHint("##FateContentSearch", "Search rewards, campaigns, or zones...", ref this.contentSearchQuery, 128))
        {
            // Search query updated
        }
        ImGui.Spacing();

        var query = this.contentSearchQuery.Trim().ToLowerInvariant();
        var campaigns = FateContentCatalog.CampaignSummaries();

        if (!string.IsNullOrEmpty(query))
        {
            var filteredCampaigns = campaigns.Where(c =>
                c.Title.ToLowerInvariant().Contains(query) ||
                c.Category.ToLowerInvariant().Contains(query) ||
                c.Detail.ToLowerInvariant().Contains(query) ||
                c.Goal.ToLowerInvariant().Contains(query)
            ).ToList();

            if (filteredCampaigns.Count > 0)
            {
                ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), $"Found {filteredCampaigns.Count} matching campaign(s).");
                foreach (var campaign in filteredCampaigns)
                {
                    this.DrawCampaignItem(campaign);
                }
            }
            else
            {
                ImGui.TextColored(new Vector4(0.98f, 0.45f, 0.38f, 1f), "No campaigns match your search. Showing all.");
                foreach (var campaign in campaigns)
                {
                    this.DrawCampaignItem(campaign);
                }
            }
        }
        else
        {
            foreach (var campaign in campaigns)
            {
                this.DrawCampaignItem(campaign);
            }
        }
    }

    private void DrawCampaignItem(FateCampaignSummary campaign)
    {
        var progress = this.GetCampaignProgress(campaign);
        ImGui.PushID(campaign.CampaignKey);
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), $"{campaign.Category}: {campaign.Title}");
        ImGui.TextWrapped(campaign.Detail);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), campaign.Goal);
        ImGui.ProgressBar(progress.Ratio, new Vector2(-1f, 0f), $"{progress.Current}/{progress.Target}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), progress.ProgressLabel);
        if (ImGui.SmallButton("Reset campaign"))
        {
            this.ResetCampaignProgress(campaign.CampaignKey);
        }
        ImGui.Spacing();
        ImGui.PopID();
    }
    private void DrawContentBoard(FateViewModel? selectedFate)
    {
        var height = this.configuration.CompactWindow ? 210f : 250f;
        if (!this.BeginCollapsiblePanel("iFateContentBoard", "Why this zone matters", new Vector2(0f, height)))
        {
            return;
        }

        var entries = this.GetZoneContentEntries(selectedFate);
        if (entries.Count == 0)
        {
            ImGui.TextWrapped("No permanent relic or Shared FATE progression is catalogued for this zone yet.");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Open the FATE content catalog above for the full tracked campaigns.");
            EndCollapsiblePanel();
            return;
        }

        var zoneName = selectedFate?.ZoneName ?? entries[0].ZoneName;
        ImGui.TextUnformatted(zoneName);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{entries.Count} permanent progression hook(s) tracked here.");
        ImGui.Spacing();

        foreach (var entry in entries)
        {
            var state = this.EnsureProgressState(entry);
            ImGui.PushID(entry.ProgressKey + entry.ZoneName);
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), $"{entry.Category}: {entry.Title}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), entry.Source);
            ImGui.TextWrapped(entry.Detail);
            ImGui.ProgressBar(this.GetProgressRatio(state.Current, state.Target), new Vector2(-1f, 0f), $"{state.Current}/{state.Target} {entry.UnitLabel}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), entry.Goal);
            if (ImGui.SmallButton("-1"))
            {
                this.AdjustProgress(entry, -1);
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("+1"))
            {
                this.AdjustProgress(entry, 1);
            }
            ImGui.SameLine();
            if (ImGui.SmallButton(state.Current >= state.Target ? "Reopen" : "Complete"))
            {
                this.SetProgress(entry, state.Current >= state.Target ? 0 : state.Target);
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("Clear"))
            {
                this.SetProgress(entry, 0);
            }
            ImGui.Spacing();
            ImGui.PopID();
        }

        EndCollapsiblePanel();
    }
    private IReadOnlyList<FateZoneContentEntry> GetZoneContentEntries(FateViewModel? selectedFate)
    {
        var zoneName = selectedFate?.ZoneName;
        if (string.IsNullOrWhiteSpace(zoneName))
        {
            zoneName = this.visibleFates.FirstOrDefault()?.ZoneName;
        }

        return FateContentCatalog.ForZone(zoneName ?? string.Empty);
    }

    private IReadOnlyList<FateZoneContentEntry> GetZoneContentEntries(uint territoryTypeRowId)
    {
        var zoneName = this.GetZoneName(territoryTypeRowId);
        return string.IsNullOrWhiteSpace(zoneName)
            ? []
            : FateContentCatalog.ForZone(zoneName);
    }

    private string? GetZoneName(uint territoryTypeRowId)
    {
        if (territoryTypeRowId == 0)
        {
            return null;
        }

        var territorySheet = this.dataManager.GetExcelSheet<TerritoryType>();
        if (territorySheet is null)
        {
            return null;
        }

        var territory = territorySheet.GetRow(territoryTypeRowId);
        if (territory.RowId != territoryTypeRowId)
        {
            return null;
        }

        var zoneName = territory.PlaceName.ValueNullable?.Name.ToString();
        return string.IsNullOrWhiteSpace(zoneName) ? null : zoneName;
    }

    private uint ResolveTerritoryTypeRowId(string zoneName)
    {
        var normalizedZoneName = FateContentCatalog.Normalize(zoneName);
        if (string.IsNullOrEmpty(normalizedZoneName))
        {
            return 0;
        }

        var territorySheet = this.dataManager.GetExcelSheet<TerritoryType>();
        if (territorySheet is null)
        {
            return 0;
        }

        var fallbackTerritoryTypeRowId = 0u;
        foreach (var territory in territorySheet)
        {
            if (territory.RowId == 0 || territory.PlaceName.RowId == 0)
            {
                continue;
            }

            var territoryZoneName = territory.PlaceName.ValueNullable?.Name.ToString();
            if (FateContentCatalog.Normalize(territoryZoneName) != normalizedZoneName)
            {
                continue;
            }

            fallbackTerritoryTypeRowId = fallbackTerritoryTypeRowId == 0 ? territory.RowId : fallbackTerritoryTypeRowId;
            if (this.aetheryteList.Any(entry => entry.TerritoryId == territory.RowId
                && entry.AetheryteData.RowId != 0
                && !entry.IsApartment
                && !entry.IsSharedHouse
                && entry.SubIndex == 0))
            {
                return territory.RowId;
            }
        }

        return fallbackTerritoryTypeRowId;
    }

    private static bool IsPlausibleFateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var trimmed = name.Trim();
        if (trimmed.Length < 3)
        {
            return false;
        }

        if (trimmed.IndexOfAny(['[', ']', '{', '}', ';', '`']) >= 0)
        {
            return false;
        }

        if (trimmed.Contains("=>", StringComparison.Ordinal)
            || trimmed.Contains("::", StringComparison.Ordinal)
            || SuspiciousScriptStyleFateName.IsMatch(trimmed))
        {
            return false;
        }

        return true;
    }

    private void DrawZoneStatsBoard()
    {
        var height = this.configuration.CompactWindow ? 210f : 250f;
        if (!this.BeginCollapsiblePanel("iFateZoneBoard", "Zone stats", new Vector2(0f, height)))
        {
            return;
        }

        if (!this.configuration.ShowZoneStats)
        {
            ImGui.TextWrapped("Zone statistics are hidden in tracker controls.");
            EndCollapsiblePanel();
            return;
        }

        var territory = this.clientState.TerritoryType;
        var zoneSnapshot = this.configuration.ZoneSnapshots.FirstOrDefault(snapshot => snapshot.TerritoryTypeRowId == territory);
        if (zoneSnapshot is null)
        {
            ImGui.TextWrapped("No zone history collected yet for this territory.");
            EndCollapsiblePanel();
            return;
        }

        ImGui.TextUnformatted(zoneSnapshot.ZoneName);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Observed {zoneSnapshot.ObservationCount} ticks  |  Avg live {ComputeAverage(zoneSnapshot.TotalLiveFatesObserved, zoneSnapshot.ObservationCount):0.0}");
        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), BuildZoneTrendLabel(zoneSnapshot));
        ImGui.TextWrapped($"Bonus sightings {zoneSnapshot.BonusObservations}  |  Boss-style windows {zoneSnapshot.BossObservations}  |  Farm-ready windows {zoneSnapshot.FarmPriorityObservations}");
        ImGui.TextWrapped($"High urgency share {ComputePercent(zoneSnapshot.HighUrgencyObservations, zoneSnapshot.ObservationCount)}  |  Last update {FormatSeenAgo(zoneSnapshot.LastUpdateUtc)}");

        EndCollapsiblePanel();
    }
    private void DrawRecentSightingsBoard()
    {
        var height = this.configuration.CompactWindow ? 210f : 250f;
        if (!this.BeginCollapsiblePanel("iFateRecentBoard", "Recent inbox activity", new Vector2(0f, height)))
        {
            return;
        }

        if (!this.configuration.EnableSightingsInbox)
        {
            ImGui.TextWrapped("Sightings inbox capture is turned off in tracker controls.");
            EndCollapsiblePanel();
            return;
        }

        var recentRecords = this.configuration.SightingsInbox
            .OrderByDescending(record => record.LastSeenUtc)
            .Take(6)
            .ToList();
        if (recentRecords.Count == 0)
        {
            ImGui.TextWrapped("No recent sightings saved yet.");
            EndCollapsiblePanel();
            return;
        }

        foreach (var record in recentRecords)
        {
            var liveMatch = this.FindVisibleSightingMatch(record);
            ImGui.TextUnformatted(record.Name);
            ImGui.TextColored(
                new Vector4(0.68f, 0.68f, 0.74f, 1f),
                $"{record.ZoneName}  |  {(liveMatch is null ? FormatSeenAgo(record.LastSeenUtc) : "live now")}  |  {(liveMatch is null ? record.Source : "Verified live")}");
            var tagLine = BuildSightingTagLine(record);
            if (!string.IsNullOrEmpty(tagLine))
            {
                ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), tagLine);
            }
            else if (!string.IsNullOrWhiteSpace(record.DetailLabel))
            {
                ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), record.DetailLabel);
            }
        }

        EndCollapsiblePanel();
    }

    private void DrawFateTable()
    {
        var compactTable = this.UseCompactLayout(980f);
        var columnCount = compactTable ? 5 : 8;
        if (!ImGui.BeginTable("iFateTable", columnCount, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY))
        {
            return;
        }

        ImGui.TableSetupColumn("Track", ImGuiTableColumnFlags.WidthFixed, 58f);
        ImGui.TableSetupColumn("FATE");
        if (!compactTable)
        {
            ImGui.TableSetupColumn("Signal", ImGuiTableColumnFlags.WidthFixed, 84f);
            ImGui.TableSetupColumn("Lvl", ImGuiTableColumnFlags.WidthFixed, 52f);
        }
        ImGui.TableSetupColumn("Progress", ImGuiTableColumnFlags.WidthFixed, 96f);
        ImGui.TableSetupColumn("Time", ImGuiTableColumnFlags.WidthFixed, 78f);
        ImGui.TableSetupColumn("Distance", ImGuiTableColumnFlags.WidthFixed, 82f);
        if (!compactTable)
        {
            ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthFixed, 88f);
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        foreach (var fate in this.visibleFates)
        {
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            var trackLabel = fate.Key == this.selectedFateKey ? "Live" : "Track";
            if (ImGui.SmallButton($"{trackLabel}##{fate.Key}"))
            {
                this.SelectTrackedFate(fate, ActivityJournalOrigin.Manual, "Tracking", fate.Key == this.selectedFateKey ? "Refocused tracked live FATE" : "Tracked live FATE from table");
            }

            ImGui.TableSetColumnIndex(1);
            var nameColor = fate.IsNearest
                ? new Vector4(0.92f, 0.88f, 0.64f, 1f)
                : fate.UrgencyColor;
            ImGui.TextColored(nameColor, fate.Name);
            ImGui.SameLine(0f, 8f);
            ImGui.TextColored(GetFateTypeColor(fate.Behavior), $"[{fate.FateTypeLabel}]");
            if (compactTable)
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{fate.ZoneName}  |  {fate.UrgencyLabel}  |  {fate.LevelText}  |  {fate.StateLabel}");
            }
            else
            {
                if (!string.IsNullOrEmpty(fate.ZoneName))
                {
                    ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), fate.ZoneName);
                }

                ImGui.TableSetColumnIndex(2);
                ImGui.TextColored(fate.UrgencyColor, fate.UrgencyLabel);

                ImGui.TableSetColumnIndex(3);
                ImGui.TextUnformatted(fate.LevelText);
            }

            ImGui.TableSetColumnIndex(compactTable ? 2 : 4);
            ImGui.ProgressBar(fate.ProgressRatio, new Vector2(-1f, 0f), fate.ProgressLabel);

            ImGui.TableSetColumnIndex(compactTable ? 3 : 5);
            ImGui.TextUnformatted(fate.TimeRemainingLabel);

            ImGui.TableSetColumnIndex(compactTable ? 4 : 6);
            ImGui.TextUnformatted(fate.DistanceLabel);

            if (!compactTable)
            {
                ImGui.TableSetColumnIndex(7);
                ImGui.TextUnformatted(fate.StateLabel);
            }
        }

        ImGui.EndTable();
    }

    private FateViewModel? GetSelectedFate()
    {
        if (this.visibleFates.Count == 0)
        {
            return null;
        }

        foreach (var fate in this.visibleFates)
        {
            if (fate.Key == this.selectedFateKey)
            {
                return fate;
            }
        }

        return this.visibleFates[0];
    }

    private IFate? GetLiveFateByKey(string fateKey)
    {
        foreach (var fate in this.fateTable)
        {
            if (fate is null || !this.fateTable.IsValid(fate))
            {
                continue;
            }

            if (fate.TerritoryType.RowId != this.clientState.TerritoryType)
            {
                continue;
            }

            if (BuildFateKey(fate) == fateKey)
            {
                return fate;
            }
        }

        return null;
    }

    // Normalize strings for fuzzy comparisons: remove punctuation, collapse whitespace, lower-case
    private static string NormalizeForMatching(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var s = input.Trim().ToLowerInvariant();
        s = Regex.Replace(s, "[^a-z0-9\\s]", " ");
        s = Regex.Replace(s, "\\s+", " ");
        return s.Trim();
    }

    private static int LevenshteinDistance(string s, string t)
    {
        if (s == null) s = string.Empty;
        if (t == null) t = string.Empty;
        var n = s.Length;
        var m = t.Length;
        if (n == 0) return m;
        if (m == 0) return n;

        var d = new int[n + 1, m + 1];
        for (int i = 0; i <= n; i++) d[i, 0] = i;
        for (int j = 0; j <= m; j++) d[0, j] = j;
        for (int i = 1; i <= n; i++)
        {
            for (int j = 1; j <= m; j++)
            {
                var cost = s[i - 1] == t[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            }
        }
        return d[n, m];
    }

    private static double NormalizedSimilarity(string a, string b)
    {
        var na = NormalizeForMatching(a);
        var nb = NormalizeForMatching(b);
        if (string.IsNullOrEmpty(na) && string.IsNullOrEmpty(nb)) return 1.0;
        if (string.IsNullOrEmpty(na) || string.IsNullOrEmpty(nb)) return 0.0;
        var dist = LevenshteinDistance(na, nb);
        var max = Math.Max(na.Length, nb.Length);
        if (max == 0) return 0.0;
        return 1.0 - (double)dist / (double)max;
    }

    private void RefreshFates()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        this.visibleFates.Clear();
        this.routeRecommendations.Clear();

        if (!this.clientState.IsLoggedIn)
        {
            this.cachedAllFates.Clear();
            this.selectedFateKey = null;
            return;
        }

        var territory = this.clientState.TerritoryType;
        if (this.ShouldRebuildFateCache(territory))
        {
            this.RebuildFateCache(territory);
        }

        using (this.ProfileRuntimeScope("RefreshFates.ApplyFilters", 4d, reportWarning: false))
        {
            foreach (var fate in this.cachedAllFates)
            {
                if (this.configuration.ShowOnlyBonusFates && !fate.HasBonus)
                {
                    continue;
                }

                if (this.configuration.ShowOnlyLikelyBossFates && !fate.IsLikelyBoss)
                {
                    continue;
                }

                if (this.configuration.ShowOnlyFarmPriority && !fate.IsFarmPriority)
                {
                    continue;
                }

                this.visibleFates.Add(fate);
            }
        }

        using (this.ProfileRuntimeScope("RefreshFates.SortAndSelect", 4d, reportWarning: false))
        {
            this.visibleFates.Sort((left, right) =>
            {
                var priorityComparison = right.PriorityScore.CompareTo(left.PriorityScore);
                if (priorityComparison != 0)
                {
                    return priorityComparison;
                }

                return left.Distance.CompareTo(right.Distance);
            });

            foreach (var fate in this.visibleFates.Take(3))
            {
                this.routeRecommendations.Add(fate);
            }
        }

        if (this.visibleFates.Count == 0)
        {
            this.selectedFateKey = null;
            return;
        }

        var selectedStillVisible = false;
        foreach (var fate in this.visibleFates)
        {
            if (fate.Key == this.selectedFateKey)
            {
                selectedStillVisible = true;
                break;
            }
        }

        if (!selectedStillVisible)
        {
            this.selectedFateKey = this.visibleFates[0].Key;
        }
    }

    private void MarkNearest(List<FateViewModel> allFates)
    {
        string? nearestKey = null;
        var nearestDistance = float.MaxValue;
        foreach (var fate in allFates)
        {
            if (fate.Distance < nearestDistance)
            {
                nearestDistance = fate.Distance;
                nearestKey = fate.Key;
            }
        }

        if (nearestKey is null)
        {
            return;
        }

        for (var i = 0; i < allFates.Count; i++)
        {
            if (allFates[i].Key == nearestKey)
            {
                allFates[i] = allFates[i] with { IsNearest = true };
                break;
            }
        }
    }

    private void UpdateZoneSnapshots(List<FateViewModel> allFates)
    {
        if (!this.configuration.ShowZoneStats || allFates.Count == 0)
        {
            return;
        }

        var territory = this.clientState.TerritoryType;
        var zoneName = allFates[0].ZoneName;
        var now = DateTime.UtcNow;
        var snapshot = this.configuration.ZoneSnapshots.FirstOrDefault(entry => entry.TerritoryTypeRowId == territory);
        if (snapshot is null)
        {
            snapshot = new ZoneSnapshot
            {
                TerritoryTypeRowId = territory,
                ZoneName = zoneName,
            };
            this.configuration.ZoneSnapshots.Add(snapshot);
        }

        if ((now - snapshot.LastUpdateUtc).TotalSeconds < 60)
        {
            return;
        }

        snapshot.ZoneName = zoneName;
        snapshot.ObservationCount += 1;
        snapshot.TotalLiveFatesObserved += allFates.Count;
        snapshot.BonusObservations += allFates.Count(fate => fate.HasBonus);
        snapshot.BossObservations += allFates.Count(fate => fate.IsLikelyBoss);
        snapshot.FarmPriorityObservations += allFates.Count(fate => fate.IsFarmPriority);
        snapshot.HighUrgencyObservations += allFates.Count(fate => fate.UrgencyLabel is "Hot" or "Last call");
        snapshot.LastUpdateUtc = now;

        this.configuration.ZoneSnapshots = this.configuration.ZoneSnapshots
            .OrderByDescending(entry => entry.LastUpdateUtc)
            .Take(20)
            .ToList();

        if ((now - this.lastHistoryPersistUtc).TotalSeconds >= 15)
        {
            this.configuration.Save();
            this.lastHistoryPersistUtc = now;
        }
    }
    private FateProgressState EnsureProgressState(FateZoneContentEntry entry)
    {
        var state = this.configuration.FateProgress.FirstOrDefault(progress => progress.ProgressKey == entry.ProgressKey);
        if (state is not null)
        {
            if (state.Target != entry.TargetCount || state.CampaignKey != entry.CampaignKey || state.Label != entry.Title)
            {
                state.Target = entry.TargetCount;
                state.CampaignKey = entry.CampaignKey;
                state.Label = entry.Title;
            }

            // Keep progress in sync with player's inventory when a mapping exists.
            try
            {
                this.SyncProgressFromInventory(entry, state);
            }
            catch (Exception ex)
            {
                this.pluginLog?.Warning(ex, "SyncProgressFromInventory threw for {ProgressKey}", entry.ProgressKey);
            }

            return state;
        }

        state = new FateProgressState
        {
            ProgressKey = entry.ProgressKey,
            CampaignKey = entry.CampaignKey,
            Label = entry.Title,
            Current = 0,
            Target = entry.TargetCount,
            UpdatedUtc = DateTime.UtcNow,
        };
        this.configuration.FateProgress.Add(state);
        try
        {
            this.SyncProgressFromInventory(entry, state);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "SyncProgressFromInventory threw for new {ProgressKey}", entry.ProgressKey);
        }

        this.configuration.Save();
        return state;
    }

    private void SyncProgressFromInventory(FateZoneContentEntry entry, FateProgressState state)
    {
        if (entry is null || state is null) return;

        try
        {
            if (this.configuration?.ProgressKeyToItemId is null || this.configuration.ProgressKeyToItemId.Count == 0)
            {
                return;
            }

            if (!this.configuration.ProgressKeyToItemId.TryGetValue(entry.ProgressKey ?? string.Empty, out var itemId) || itemId == 0)
            {
                return;
            }

            var count = ClientInterop.GetInventoryItemCount(itemId);
            var newCurrent = Math.Clamp((int)count, 0, entry.TargetCount);
            if (newCurrent != state.Current)
            {
                var previous = state.Current;
                state.Current = newCurrent;
                state.UpdatedUtc = DateTime.UtcNow;
                this.configuration.Save();
                this.RecordActivity(
                    ActivityJournalOrigin.Manual,
                    "Progress",
                    "Synced progress from inventory",
                    $"{entry.ProgressKey}: {previous} -> {newCurrent} (via item {itemId})",
                    fateName: entry.Title);
                if (this.pluginLog is not null)
                {
                    this.pluginLog.Information(
                        "Synced progress for {ProgressKey} from inventory: {Prev} -> {New} (item {ItemId})",
                        [entry.ProgressKey ?? string.Empty, previous, newCurrent, itemId]);
                }
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "Failed inventory sync for {ProgressKey}", entry.ProgressKey);
        }
    }

    private void PopulateProgressKeyItemMappingsFromDataManager()
    {
        if (this.configuration is null || this.dataManager is null) return;
        try
        {
            if (this.configuration.ProgressKeyToItemId is null)
            {
                this.configuration.ProgressKeyToItemId = new Dictionary<string, uint>();
            }

            var seededAtmaMappings = false;
            foreach (var atmaEntry in ArrAtmaCatalog.Entries)
            {
                if (!this.configuration.ProgressKeyToItemId.TryGetValue(atmaEntry.ProgressKey, out var existingItemId)
                    || existingItemId != atmaEntry.ItemId)
                {
                    this.configuration.ProgressKeyToItemId[atmaEntry.ProgressKey] = atmaEntry.ItemId;
                    seededAtmaMappings = true;
                    this.pluginLog?.Information("Mapped ARR Atma progress {ProgressKey} -> item {ItemId} ({Name})", atmaEntry.ProgressKey, atmaEntry.ItemId, atmaEntry.Name);
                }
            }

            if (seededAtmaMappings)
            {
                this.configuration.Save();
            }

            var atmaEntries = FateContentCatalog.ForCampaign(ArrAtmaCatalog.CampaignKey)
                .Where(entry => !ArrAtmaCatalog.TryGetItemId(entry.ProgressKey, out _))
                .ToArray();
            if (atmaEntries.Length == 0) return;

            var itemSheet = this.dataManager.GetExcelSheet<Item>();
            if (itemSheet is null) return;

            foreach (var entry in atmaEntries)
            {
                try
                {
                    var targetNorm = NormalizeForMatching(entry.Title ?? string.Empty);
                    if (string.IsNullOrEmpty(targetNorm)) continue;

                    Item best = default;
                    bool bestFound = false;
                    double bestScore = 0.0;
                    // iterate items and compute similarity to the atma title
                    foreach (var row in itemSheet)
                    {
                        var name = row.Name.ToString();
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        var score = NormalizedSimilarity(targetNorm, name);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = row;
                            bestFound = true;
                        }
                    }

                    // Accept reasonably high similarity matches
                    if (bestFound && bestScore >= 0.7)
                    {
                        this.configuration.ProgressKeyToItemId[entry.ProgressKey] = (uint)best.RowId;
                        this.pluginLog?.Information("Auto-mapped progress {ProgressKey} -> item {ItemId} ({Title}) (score={Score:0.00})", entry.ProgressKey, best.RowId, best.Name.ToString(), bestScore);
                    }
                }
                catch (Exception ex)
                {
                    this.pluginLog?.Warning(ex, "Failed to auto-map item for {ProgressKey}", entry.ProgressKey);
                }
            }

            if (this.configuration.ProgressKeyToItemId.Count > 0)
            {
                this.configuration.Save();
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "PopulateProgressKeyItemMappingsFromDataManager failed");
        }
    }

    private CampaignProgress GetCampaignProgress(FateCampaignSummary campaign)
    {
        var entries = FateContentCatalog.ForCampaign(campaign.CampaignKey)
            .GroupBy(entry => entry.ProgressKey)
            .Select(group => group.First())
            .ToList();

        var target = entries.Sum(entry => entry.TargetCount);
        if (target <= 0)
        {
            target = campaign.TargetCount;
        }

        var current = 0;
        foreach (var entry in entries)
        {
            var state = this.EnsureProgressState(entry);
            current += Math.Clamp(state.Current, 0, state.Target);
        }

        current = Math.Clamp(current, 0, target);
        var label = target > 0
            ? $"{current}/{target} complete across {entries.Count} tracked objective(s)."
            : "No tracked objectives yet.";

        return new CampaignProgress(current, target, label);
    }

    private void AdjustProgress(FateZoneContentEntry entry, int delta)
    {
        var state = this.EnsureProgressState(entry);
        this.SetProgress(entry, state.Current + delta);
    }

    private void SetProgress(FateZoneContentEntry entry, int value)
    {
        var state = this.EnsureProgressState(entry);
        var previous = state.Current;
        var clamped = Math.Clamp(value, 0, state.Target);
        if (clamped == previous)
        {
            return;
        }

        state.Current = clamped;
        state.Target = entry.TargetCount;
        state.CampaignKey = entry.CampaignKey;
        state.Label = entry.Title;
        state.UpdatedUtc = DateTime.UtcNow;
        this.configuration.Save();
        this.RecordActivity(
            this.currentActivityContext?.Origin ?? ActivityJournalOrigin.Manual,
            this.currentActivityContext?.Area ?? "Progress",
            "Updated tracked progress",
            $"{entry.ProgressKey}: {previous} -> {clamped} of {state.Target}.",
            fateName: entry.Title);
    }

    private void ResetCampaignProgress(string campaignKey)
    {
        var changed = false;
        foreach (var state in this.configuration.FateProgress.Where(progress => progress.CampaignKey == campaignKey))
        {
            if (state.Current == 0)
            {
                continue;
            }

            state.Current = 0;
            state.UpdatedUtc = DateTime.UtcNow;
            changed = true;
        }

        if (changed)
        {
            this.configuration.Save();
        }
    }

    private float GetProgressRatio(int current, int target)
    {
        if (target <= 0)
        {
            return 0f;
        }

        return Math.Clamp((float)current / target, 0f, 1f);
    }

    private void SetRouteActionStatus(string message, Vector4 color)
    {
        var messageChanged = !string.Equals(this.routeActionStatus, message, StringComparison.Ordinal);
        this.routeActionStatus = message;
        this.routeActionStatusColor = color;
        if (messageChanged)
        {
            this.RecordRouteStatusActivity(message);
        }

        if (messageChanged && ShouldCaptureStatusDiagnostic(color))
        {
            this.ReportRuntimeWarning("Route", message);
        }
    }

    private void ShareFateToChat(FateViewModel fate, bool includeNearestAetheryte)
    {
        using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Manual, "Sharing", fate.Key, fate.Name);
        this.RecordManualActivity("Sharing", "Shared tracked FATE to chat", includeNearestAetheryte ? "Included nearest aetheryte hint." : "Map link only.", fate.Key, fate.Name);
        if (!this.TryBuildMapLink(fate, out var mapId, out var mapCoordinates, out _))
        {
            this.SetRouteActionStatus("I couldn't build a map link for that FATE.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var builder = new SeStringBuilder()
            .AddText($"iFate route: {fate.Name} ")
            .AddMapLink(fate.TerritoryTypeRowId, mapId, mapCoordinates.X, mapCoordinates.Y, 0f);

        if (includeNearestAetheryte)
        {
            var nearest = this.GetNearestAetheryteHint(fate);
            if (nearest is not null)
            {
                builder.AddText($" | aetheryte: {nearest.Name} ({nearest.GilCost} gil)");
            }
        }

        this.chatGui.Print(builder.Build(), "iFate", null);
        this.SetRouteActionStatus("Shared the route in chat.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    private void TeleportToNearestAetheryte(AetheryteRouteHint nearest)
    {
        using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Manual, "Teleport");
        this.RecordManualActivity("Teleport", "Teleport button pressed", $"Target aetheryte: {nearest.Name} ({nearest.GilCost} gil).");
        if (this.IsAtRouteAetheryte(nearest))
        {
            this.SetRouteActionStatus($"Already at {nearest.Name}; no teleport needed.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            return;
        }

        if (this.IsTeleportOperationActive(out var busyDetail))
        {
            this.RecordManualActivity("Teleport", "Teleport blocked", busyDetail);
            this.SetRouteActionStatus(busyDetail, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            this.SetRouteActionStatus("Your position hasn't loaded yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        // Convert MainWindow.AetheryteRouteHint to the TeleportManager's AetheryteRouteHint
        var hint = new iFate.Services.AetheryteRouteHint(nearest.AetheryteId, nearest.TerritoryTypeRowId, nearest.Name, nearest.WorldPosition, nearest.WorldDistance, nearest.GilCost, nearest.IsFavourite, nearest.TeleportCommand);
        this.teleportManager.StageTeleport(hint, localPlayer.Position);

        if (!this.IsMounted())
        {
            if (!this.IsMountedOrMounting() && this.CanMount())
            {
                this.TryMountUp();
            }

            this.SetRouteActionStatus($"Mounting up before teleporting to {nearest.Name}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var (started, staged) = this.teleportOrchestrator.TryStartTeleport(nearest.AetheryteId);
        if (staged)
        {
            // Teleport was staged awaiting mount; preserve activeManualTeleport and return
            this.SetRouteActionStatus($"Mounting up before teleporting to {nearest.Name} (staged).", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (!started)
        {
            this.activeManualTeleport = null;
            this.SetRouteActionStatus($"I couldn't start the teleport to {nearest.Name}.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var current = this.teleportManager.ActiveManualTeleport;
        if (current is not null)
        {
            // update started fields
            this.teleportManager.ActiveManualTeleport = current with { StartedUtc = DateTime.UtcNow, StartPosition = localPlayer.Position };
        }

        this.SetRouteActionStatus($"Teleporting to {nearest.Name} for {nearest.GilCost} gil (mount-first).", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private unsafe bool TryTeleportToAetheryte(AetheryteRouteHint nearest)
    {
        try
        {
            return TelepoAdapter.Teleport((int)nearest.AetheryteId);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "Failed to teleport to aetheryte {AetheryteId} ({AetheryteName}).", nearest.AetheryteId, nearest.Name);
            return false;
        }
    }

    private void TryProcessManualTeleport()
    {
        var activeTeleport = this.teleportManager.ActiveManualTeleport;
        if (activeTeleport is null)
        {
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return;
        }

        if (activeTeleport.StartedUtc == DateTime.MinValue)
        {
            if (!this.IsMounted())
            {
                if (!this.IsMountedOrMounting() && this.CanMount())
                {
                    this.TryMountUp();
                }

                return;
            }

            if (!this.teleportOrchestrator.TryStartTeleport(activeTeleport.TeleportHint.AetheryteId).started)
            {
                return;
            }

            this.teleportManager.ActiveManualTeleport = activeTeleport with
            {
                StartedUtc = DateTime.UtcNow,
                StartPosition = localPlayer.Position,
            };
            return;
        }

        var sameTerritory = this.clientState.TerritoryType == activeTeleport.TeleportHint.TerritoryTypeRowId;
        var playerWorld = new Vector2(localPlayer.Position.X, localPlayer.Position.Z);
        var nearPlannedAetheryte = sameTerritory
            && Vector2.Distance(playerWorld, activeTeleport.TeleportHint.WorldPosition) <= RouteTeleportCompletionDistance;
        var movedFarEnough = sameTerritory
            && Vector3.Distance(localPlayer.Position, activeTeleport.StartPosition) >= RouteTeleportCompletionDistance;
        if (nearPlannedAetheryte || movedFarEnough || (DateTime.UtcNow - activeTeleport.StartedUtc).TotalSeconds >= RouteTeleportTimeoutSeconds)
        {
            this.teleportManager.Clear();
        }
    }

    private bool IsTeleportOperationActive(out string detail)
    {
        this.TryProcessManualTeleport();

        if (this.activeRouteTeleport is { } routeTeleport)
        {
            detail = routeTeleport.CompletedUtc is null
                ? $"Teleport to {routeTeleport.TeleportHint.Name} is already under way."
                : $"Teleport handoff to {routeTeleport.TeleportHint.Name} is still finishing.";
            return true;
        }

        if (this.activeManualTeleport is { } manualTeleport)
        {
            detail = manualTeleport.StartedUtc == DateTime.MinValue
                ? $"Mounting up before teleporting to {manualTeleport.TeleportHint.Name}."
                : $"Teleport to {manualTeleport.TeleportHint.Name} is already under way.";
            return true;
        }

        detail = string.Empty;
        return false;
    }

    private bool IsAtRouteAetheryte(AetheryteRouteHint nearest)
    {
        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null || this.clientState.TerritoryType != nearest.TerritoryTypeRowId)
        {
            return false;
        }

        var playerWorld = new Vector2(localPlayer.Position.X, localPlayer.Position.Z);
        return Vector2.Distance(playerWorld, nearest.WorldPosition) <= RouteTeleportCompletionDistance;
    }

    private void OpenFateOnMap(FateViewModel fate)
    {
        using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Manual, "Map", fate.Key, fate.Name);
        this.RecordManualActivity("Map", "Opened tracked FATE on map", fate.ZoneName, fate.Key, fate.Name);
        if (!this.TryBuildMapLink(fate, out _, out _, out var mapLink))
        {
            this.SetRouteActionStatus("I couldn't open the map for that FATE.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.gameGui.OpenMapWithMapLink(mapLink);
        this.SetRouteActionStatus("Opened the map for the tracked FATE.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    // Chat log scanning: locate FFXIV chat log files and tail them looking for configured
    // FATE completion patterns. Adds matching lines to Configuration.FateCompletions.
    private void ScanChatLogs()
    {
        using var scope = this.ProfileRuntimeFunction(15d, reportWarning: false);

        if ((DateTime.UtcNow - this.lastChatScanUtc) < this.ChatScanInterval) return;
        this.lastChatScanUtc = DateTime.UtcNow;

        try
        {
            this.RemoveSuspiciousPendingLogCompletions();

            using (this.ProfileRuntimeScope("ScanChatLogs.RegexInit", 3d, reportWarning: false))
            {
                if (this.fateCompletionRegex is null)
                {
                    var patterns = this.configuration.FateCompletionPatterns ?? new List<string>();
                    this.fateCompletionRegex = patterns.Select(p => new Regex(p, RegexOptions.Compiled)).ToList();
                }
            }

            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(docs)) return;

            var basePath = Path.Combine(docs, "My Games", "FINAL FANTASY XIV - A Realm Reborn");
            if (!Directory.Exists(basePath)) return;

            using (this.ProfileRuntimeScope("ScanChatLogs.DirectoryScan", 12d, $"basePath={basePath}", reportWarning: false))
            {
                foreach (var charDir in Directory.EnumerateDirectories(basePath))
                {
                    var dirName = Path.GetFileName(charDir) ?? string.Empty;
                    if (!dirName.StartsWith("FFXIV_CHR", StringComparison.OrdinalIgnoreCase)) continue;

                    var candidateFolders = new[] { "ChatLogs", "chatlogs", "ChatLog", "chatlog" };
                    foreach (var cand in candidateFolders)
                    {
                        var chatFolder = Path.Combine(charDir, cand);
                        if (!Directory.Exists(chatFolder)) continue;

                        foreach (var file in Directory.EnumerateFiles(chatFolder).OrderBy(f => f))
                        {
                            try
                            {
                                ProcessChatLogFile(file);
                            }
                            catch (Exception ex)
                            {
                                this.pluginLog?.Warning(ex, "Failed processing chat log file {File}", file);
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "ScanChatLogs threw");
        }
    }

    private void ProcessChatLogFile(string filePath)
    {
        using var scope = this.ProfileRuntimeFunction(8d, $"file={Path.GetFileName(filePath)}", reportWarning: false);

        if (!File.Exists(filePath)) return;

        var offset = 0L;
        if (this.chatFileOffsets.TryGetValue(filePath, out var known))
        {
            offset = known;
        }
        else
        {
            // If we have no recorded offset and we already have completions, avoid scanning historic logs again
            offset = 0;
        }

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (offset > fs.Length) offset = 0;
        fs.Seek(offset, SeekOrigin.Begin);
        using var sr = new StreamReader(fs);
        var contents = sr.ReadToEnd();
        var newPos = fs.Position;
        this.chatFileOffsets[filePath] = newPos;

        if (string.IsNullOrEmpty(contents)) return;

        var lines = contents.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line)) continue;

            foreach (var rx in this.fateCompletionRegex ?? Enumerable.Empty<Regex>())
            {
                try
                {
                    var match = rx.Match(line);
                    if (match.Success)
                    {
                        var key = $"log:{Path.GetFileName(filePath)}:{line.GetHashCode()}:{line.Length}";
                        if (this.configuration.FateCompletions.Any(c => c.Key == key)) break;

                        var rec = this.BuildChatLogCompletionRecord(key, line, match);
                        if (rec is null)
                        {
                            break;
                        }

                        this.configuration.FateCompletions.Add(rec);
                        this.configuration.Save();
                        this.RecordAutomatedActivity("Completions", "Detected pending completion", $"Source=chat log; awaiting mapping. {rec.Name}", rec.Key, rec.Name);
                        this.pluginLog?.Information("Detected fate completion from chat log: {Name}", rec.Name);
                        break;
                    }
                }
                catch (Exception ex)
                {
                    this.pluginLog?.Warning(ex, "Regex check failed on line");
                }
            }
        }
    }

    private FateCompletionRecord? BuildChatLogCompletionRecord(string key, string line, Match match)
    {
        var knownFate = this.TryResolveKnownFateFromLogLine(line);
        var extractedName = knownFate?.Name ?? this.ExtractCompletionNameFromLogMatch(match, line);
        if (!IsPlausibleFateName(extractedName))
        {
            return null;
        }

        var completionName = extractedName!.Trim();

        return new FateCompletionRecord
        {
            Key = key,
            Name = completionName,
            TerritoryTypeRowId = knownFate?.TerritoryTypeRowId ?? 0,
            CompletedUtc = DateTime.UtcNow,
        };
    }

    private FateViewModel? TryResolveKnownFateFromLogLine(string line)
        => this.visibleFates
            .Concat(this.lastSeenFates.Values)
            .Where(fate => !string.IsNullOrWhiteSpace(fate.Name)
                && line.IndexOf(fate.Name, StringComparison.OrdinalIgnoreCase) >= 0)
            .GroupBy(fate => $"{fate.TerritoryTypeRowId}:{fate.Name}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderByDescending(fate => fate.Name.Length)
            .FirstOrDefault();

    private string? ExtractCompletionNameFromLogMatch(Match match, string line)
    {
        foreach (var groupName in new[] { "FateName", "fateName", "FATE", "Fate", "Name", "name", "Title", "title" })
        {
            if (!match.Groups.TryGetValue(groupName, out var namedGroup))
            {
                continue;
            }

            var candidate = namedGroup.Value.Trim();
            if (IsPlausibleFateName(candidate))
            {
                return candidate;
            }
        }

        for (var i = 1; i < match.Groups.Count; i++)
        {
            var candidate = match.Groups[i].Value.Trim();
            if (IsPlausibleFateName(candidate))
            {
                return candidate;
            }
        }

        return IsPlausibleFateName(line) ? line.Trim() : null;
    }

    private void RemoveSuspiciousPendingLogCompletions()
    {
        var removedCount = this.configuration.FateCompletions.RemoveAll(record => !record.Applied
            && !string.IsNullOrEmpty(record.Key)
            && record.Key.StartsWith("log:", StringComparison.OrdinalIgnoreCase)
            && !IsPlausibleFateName(record.Name));
        if (removedCount <= 0)
        {
            return;
        }

        this.configuration.Save();
        this.ClearPendingCompletionMappingWait();
        this.RecordAutomatedActivity("Completions", "Dropped suspicious chat-log completions", $"Removed {removedCount} invalid log-derived completion record(s).");
        this.pluginLog?.Information("Removed {Count} suspicious chat-log completion record(s) from the pending inbox.", removedCount);
    }

    private void TryAutoTrackVisibleFates()
    {
        using var scope = this.ProfileRuntimeFunction(6d, reportWarning: false);

        if (!this.configuration.AutoTrackFateCampaigns) return;
        if (this.visibleFates.Count == 0) return;

        var changed = false;
        foreach (var fate in this.visibleFates)
        {
            var entries = this.GetZoneContentEntries(fate);
            foreach (var entry in entries)
            {
                try
                {
                    var state = this.EnsureProgressState(entry);
                    if (!state.IsTracked && state.Current < state.Target)
                    {
                        state.IsTracked = true;
                        state.UpdatedUtc = DateTime.UtcNow;
                        changed = true;
                        this.RecordAutomatedActivity("Tracking", "Auto-tracked visible campaign progress", $"{entry.ProgressKey} in {entry.ZoneName}.");
                        this.pluginLog?.Information("Auto-tracking fate progress {ProgressKey} for zone {Zone}", entry.ProgressKey, entry.ZoneName);
                    }
                }
                catch (Exception ex)
                {
                    this.ReportRuntimeWarning("Auto-track", $"Auto-tracking failed for {entry.ProgressKey}.", ex);
                }
            }
        }

        if (changed) this.configuration.Save();
    }

    private void TryProcessPendingFateCompletions()
    {
        using var scope = this.ProfileRuntimeFunction(6d, reportWarning: false);

        var pending = this.configuration.FateCompletions.Where(c => !c.Applied).ToList();
        if (pending.Count == 0) return;

        // Only auto-apply ready completions when the setting is enabled. Otherwise leave
        // them as pending so the user can map or credit them manually from the UI.
        if (this.configuration.AutoApplyMappedCompletions)
        {
            this.ApplyAllPendingCompletions(
                this.configuration.AutoTrackOnApply,
                ActivityJournalOrigin.Automated,
                allowOnlineLookup: false);
        }
    }

    private FateZoneContentEntry? MapCompletionToEntry(FateCompletionRecord rec)
    {
        using var scope = this.ProfileRuntimeFunction(4d, $"key={rec?.Key}", reportWarning: false);

        try
        {
            if (rec is null) return null;
            if (!string.IsNullOrWhiteSpace(rec.Name) && !IsPlausibleFateName(rec.Name)) return null;

            // Log-based completions: try to match visible fate names
            if (!string.IsNullOrEmpty(rec.Key) && rec.Key.StartsWith("log:", StringComparison.OrdinalIgnoreCase))
            {
                var match = this.visibleFates.FirstOrDefault(f => !string.IsNullOrEmpty(f.Name) && rec.Name.IndexOf(f.Name, StringComparison.OrdinalIgnoreCase) >= 0);
                if (match != null)
                {
                    var entries = this.GetZoneContentEntries(match);
                    if (entries.Count > 0) return entries[0];
                }
            }

            // Key-based composited format: Territory:Name:Level:... -> pick name
            if (!string.IsNullOrEmpty(rec.Key))
            {
                var parts = rec.Key.Split(':', 3);
                if (parts.Length >= 2)
                {
                    var fateName = parts[1];
                    var match = this.visibleFates.FirstOrDefault(f => string.Equals(f.Name, fateName, StringComparison.OrdinalIgnoreCase))
                        ?? this.lastSeenFates.Values.FirstOrDefault(f => string.Equals(f.Name, fateName, StringComparison.OrdinalIgnoreCase));

                    if (match != null)
                    {
                        var entries = this.GetZoneContentEntries(match);
                        if (entries.Count > 0) return entries[0];
                    }
                }
            }

            if (rec.TerritoryTypeRowId != 0)
            {
                var entries = this.GetZoneContentEntries(rec.TerritoryTypeRowId);
                if (entries.Count > 0) return entries[0];
            }

            // As a fallback, try fuzzy match against catalog titles, zone names, and campaign/progress keys
            var normalized = rec.Name?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!string.IsNullOrEmpty(normalized))
            {
                var candidates = FateContentCatalog.AllEntries()
                    .Where(e =>
                        (!string.IsNullOrEmpty(e.Title) && e.Title.ToLowerInvariant().Contains(normalized))
                        || (!string.IsNullOrEmpty(e.ZoneName) && e.ZoneName.ToLowerInvariant().Contains(normalized))
                        || (!string.IsNullOrEmpty(e.CampaignKey) && e.CampaignKey.ToLowerInvariant().Contains(normalized))
                        || (!string.IsNullOrEmpty(e.ProgressKey) && e.ProgressKey.ToLowerInvariant().Contains(normalized))
                        || normalized.Contains(e.Title.ToLowerInvariant())
                        || normalized.Contains(e.ZoneName.ToLowerInvariant())
                    )
                    .ToList();

                if (candidates.Count > 0)
                {
                    this.pluginLog?.Information("Completion mapping: fuzzy matched {Count} candidate(s) for '{Name}' (sample: {Sample}). Using first match.", candidates.Count, rec.Name ?? "<null>", candidates[0].Title ?? "<null>");
                    return candidates[0];
                }

                // Token-overlap fallback: score entries by shared keyword tokens between
                // the detected completion name and the content entry title/zone/progress keys.
                try
                {
                    var recTokens = new HashSet<string>(this.TokenizeFateName(rec.Name ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                    if (recTokens.Count > 0)
                    {
                        var scored = FateContentCatalog.AllEntries()
                            .Select(e =>
                            {
                                var titleTokens = new HashSet<string>(this.TokenizeFateName(e.Title ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                                var zoneTokens = new HashSet<string>(this.TokenizeFateName(e.ZoneName ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                                var keyTokens = new HashSet<string>(this.TokenizeFateName(((e.ProgressKey ?? string.Empty) + " " + (e.CampaignKey ?? string.Empty)).Trim()), StringComparer.OrdinalIgnoreCase);

                                var score = recTokens.Intersect(titleTokens).Count() * 4
                                            + recTokens.Intersect(zoneTokens).Count() * 2
                                            + recTokens.Intersect(keyTokens).Count();
                                return (Entry: e, Score: score);
                            })
                            .Where(x => x.Score > 0)
                            .OrderByDescending(x => x.Score)
                            .ToList();

                        if (scored.Count > 0)
                        {
                            var best = scored[0];
                            this.pluginLog?.Information("Completion mapping: token-scored match {Score} candidate(s) for '{Name}' -> {Title} in {Zone}", best.Score, rec.Name ?? "<null>", best.Entry.Title ?? "<null>", best.Entry.ZoneName ?? "<null>");
                            return best.Entry;
                        }
                    }
                }
                catch (Exception ex)
                {
                    this.pluginLog?.Warning(ex, "Completion mapping: token-overlap fallback failed for {Key}", rec.Key);
                }

                // Fuzzy similarity fallback: Levenshtein-based normalized similarity
                try
                {
                    var nameNorm = NormalizeForMatching(rec.Name ?? string.Empty);
                    if (!string.IsNullOrEmpty(nameNorm))
                    {
                        var fuzzy = FateContentCatalog.AllEntries()
                            .Select(e =>
                            {
                                var title = e.Title ?? string.Empty;
                                var zone = e.ZoneName ?? string.Empty;
                                var keys = ((e.ProgressKey ?? string.Empty) + " " + (e.CampaignKey ?? string.Empty)).Trim();
                                var score = Math.Max(NormalizedSimilarity(nameNorm, title), Math.Max(NormalizedSimilarity(nameNorm, zone), NormalizedSimilarity(nameNorm, keys)));
                                return (Entry: e, Score: score);
                            })
                            .OrderByDescending(x => x.Score)
                            .ToList();

                        if (fuzzy.Count > 0 && fuzzy[0].Score >= 0.45)
                        {
                            var best = fuzzy[0];
                            this.pluginLog?.Information("Completion mapping: fuzzy-levenshtein matched {Score:0.00} for '{Name}' -> {Title} in {Zone}", best.Score, rec.Name ?? "<null>", best.Entry.Title ?? "<null>", best.Entry.ZoneName ?? "<null>");
                            return best.Entry;
                        }
                    }
                }
                catch (Exception ex)
                {
                    this.pluginLog?.Warning(ex, "Completion mapping: fuzzy fallback failed for {Key}", rec.Key);
                }
            }
        }
        catch (Exception ex)
        {
            this.ReportRuntimeWarning("Completion mapping", $"Completion mapping failed for {rec?.Key ?? "<null>"}.", ex);
        }

        return null;
    }

    private void TrackCampaignForEntry(FateZoneContentEntry entry, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual)
    {
        try
        {
            var state = this.EnsureProgressState(entry);
            if (!state.IsTracked)
            {
                state.IsTracked = true;
                state.UpdatedUtc = DateTime.UtcNow;
                this.configuration.Save();
                this.RecordActivity(origin, "Tracking", "Tracked campaign progress", $"{entry.ProgressKey} in {entry.ZoneName}.");
                this.pluginLog?.Information("Tracking campaign {CampaignKey} for {ProgressKey}", entry.CampaignKey, entry.ProgressKey);
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "TrackCampaignForEntry threw for {ProgressKey}", entry.ProgressKey);
        }
    }

    private void ApplyDetectedCompletionToEntry(FateCompletionRecord rec, FateZoneContentEntry entry, bool trackCampaign)
    {
        try
        {
            using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Automated, "Completions", rec.Key, rec.Name);
            this.AdjustProgress(entry, 1);
            if (trackCampaign)
            {
                this.TrackCampaignForEntry(entry, ActivityJournalOrigin.Automated);
            }

            rec.Applied = true;
            this.configuration.Save();
            this.RecordAutomatedActivity(
                "Completions",
                "Applied detected completion",
                $"Mapped {rec.Key} to {entry.ProgressKey} (track={trackCampaign}).",
                rec.Key,
                rec.Name);
            this.pluginLog?.Information(
                "Applied detected completion {Key} to {ProgressKey} (track={Track})",
                rec.Key,
                entry.ProgressKey,
                trackCampaign);
            this.ShowToast(
                $"Applied completion to {entry.Title}",
                2200);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "ApplyDetectedCompletionToEntry threw for {Key}", rec.Key);
        }
    }

    private void HandleDetectedFateCompletion(FateCompletionRecord rec)
    {
        if (this.activeFateInteraction is { } interaction && string.Equals(interaction.FateKey, rec.Key, StringComparison.Ordinal))
        {
            var duration = (rec.CompletedUtc - interaction.ArmedUtc).TotalSeconds;
            this.RecordSuccessfulCombatLearning(interaction, rec, duration);
        }

        var affectsActiveAutomation = string.Equals(this.activeRoute?.FateKey, rec.Key, StringComparison.Ordinal)
            || string.Equals(this.activeArrival?.FateKey, rec.Key, StringComparison.Ordinal)
            || string.Equals(this.activeFateInteraction?.FateKey, rec.Key, StringComparison.Ordinal);
        if (!affectsActiveAutomation)
        {
            return;
        }

        this.pendingFateChainContinuation = this.TryCreatePendingFateChainState(rec, out var pendingChain)
            ? pendingChain
            : null;
        this.DeferContinuousFateAutomation(rec.Key, rec.Name, ContinuousFateCompletionCooldown, "recent completion");
        this.StopMovementInternal(clearRoute: true);
        var armedPostFateMount = this.ArmPostFateMount(rec);
        if (armedPostFateMount)
        {
            this.TryProcessPostFateMount();
        }
        else if (this.pendingFateChainContinuation is not null)
        {
            this.SetRouteActionStatus($"{rec.Name} just finished, so I'm staying on foot while I watch for a chain follow-up.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        else if (this.configuration.EnableContinuousFateAutomation)
        {
            this.SetRouteActionStatus($"{rec.Name} just finished, so I'll pick the next FATE on foot.", ContinuousFateArmedColor);
        }
        else
        {
            this.SetRouteActionStatus($"{rec.Name} just finished, and I'm staying on foot for the next move.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        if (this.pendingFateChainContinuation is not null)
        {
            this.pluginLog?.Information(
                armedPostFateMount
                    ? "Stopped active automation because {FateName} completed; mounting before any follow-up action and watching up to {WindowSeconds:0}s for a chained follow-up near {Position}."
                    : "Stopped active automation because {FateName} completed; force walking is enabled, so follow-up automation will stay on foot while watching up to {WindowSeconds:0}s for a chained follow-up near {Position}.",
                rec.Name,
                FateChainContinuationWindowSeconds,
                this.pendingFateChainContinuation.Position);
            return;
        }

        this.pluginLog?.Information(
            armedPostFateMount
                ? "Stopped active automation because {FateName} completed; mounting before any follow-up action."
                : "Stopped active automation because {FateName} completed; force walking is enabled, so follow-up automation will continue on foot.",
            rec.Name);
    }

    private bool ArmPostFateMount(FateCompletionRecord rec)
    {
        this.pendingPostFateMount = new PostFateMountState(rec.Key, rec.Name, DateTime.UtcNow, DateTime.MinValue);
        this.RecordAutomatedActivity("Routing", "Post-fate mount armed", $"Mounting up after {rec.Name} before deciding what comes next.", rec.Key, rec.Name);
        this.SetRouteActionStatus($"{rec.Name} just finished, so I'm mounting up before the next move.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private void TryProcessPostFateMount()
    {
        var pending = this.pendingPostFateMount;
        if (pending is null || !this.clientState.IsLoggedIn || this.objectTable.LocalPlayer is null)
        {
            return;
        }

        if (this.IsMounted())
        {
            this.pendingPostFateMount = null;
            this.RecordAutomatedActivity("Routing", "Completed post-fate mount", $"Mounted after {pending.FateName} and ready for the next step.", pending.FateKey, pending.FateName);
            if (this.activeRoute is not null)
            {
                this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm back on the way to {this.activeRoute.FateName}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            }
            else if (this.pendingFateChainContinuation is not null)
            {
                this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm mounted while I watch for a chain follow-up.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }
            else if (this.configuration.EnableContinuousFateAutomation)
            {
                this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm mounted for the next FATE that shows up.", ContinuousFateArmedColor);
            }
            else
            {
                this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm mounted while I wait for the next call.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }

            return;
        }

        if (this.IsMountedOrMounting())
        {
            this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm finishing the post-fate mount.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - pending.ArmedUtc) >= PostFateMountTimeout)
        {
            this.RecordAutomatedActivity("Routing", "Post-fate mount waiting", $"Mount stayed unavailable for {PostFateMountTimeout.TotalSeconds:0}s after {pending.FateName}; continuing to wait until mount is available.", pending.FateKey, pending.FateName);
            this.pluginLog?.Information(
                "Post-fate mount timed out for {FateName} after {TimeoutSeconds:0}s; continuing to wait for mount availability.",
                pending.FateName,
                PostFateMountTimeout.TotalSeconds);
            this.SetRouteActionStatus($"{pending.FateName} just finished, but mount is still unavailable; waiting before next action.", new Vector4(0.84f, 0.76f, 0.50f, 1f));

            return;
        }

        if (!this.CanMount())
        {
            this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm waiting for the mount to become available.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if ((now - pending.LastAttemptUtc) < PostFateMountRetryInterval)
        {
            return;
        }

        this.pendingPostFateMount = pending with { LastAttemptUtc = now };
        if (!this.TryMountUp())
        {
            this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm trying the mount again.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        this.SetRouteActionStatus($"{pending.FateName} just finished, so I'm mounting up before the next move.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private void ClearPendingPostFateMount()
    {
        this.pendingPostFateMount = null;
    }

    private void TryContinuePendingFateChain()
    {
        if (this.pendingPostFateMount is not null)
        {
            return;
        }

        var pending = this.pendingFateChainContinuation;
        if (pending is null)
        {
            return;
        }

        if (this.activeRoute is not null || this.activeRouteTeleport is not null || this.activeArrival is not null || this.activeFateInteraction is not null)
        {
            this.pendingFateChainContinuation = null;
            return;
        }

        var elapsedSeconds = (DateTime.UtcNow - pending.CompletedUtc).TotalSeconds;
        if (elapsedSeconds > FateChainContinuationWindowSeconds)
        {
            this.pendingFateChainContinuation = null;
            this.pluginLog?.Information(
                "Chain watch expired for {FateName}; no fresh follow-up appeared within {WindowSeconds:0}s.",
                pending.FateName,
                FateChainContinuationWindowSeconds);
            return;
        }

        var successor = this.FindPendingChainSuccessor(pending);
        if (successor is null)
        {
            return;
        }

        this.pendingFateChainContinuation = null;
        this.ResumeAutomationForChainedFate(pending, successor);
    }

    private FateViewModel? FindPendingChainSuccessor(PendingFateChainState pending)
    {
        var freshSpawnThreshold = pending.CompletedUtc.AddMilliseconds(-250);
        return this.cachedAllFates
            .Where(fate => fate.TerritoryTypeRowId == pending.TerritoryTypeRowId
                && !string.Equals(fate.Key, pending.FateKey, StringComparison.Ordinal))
            .Select(fate => new
            {
                Fate = fate,
                Distance = Vector2.Distance(fate.Position.ToVector2(), pending.Position.ToVector2()),
                FirstSeenUtc = this.liveFateFirstSeenUtc.TryGetValue(fate.Key, out var firstSeenUtc)
                    ? firstSeenUtc
                    : DateTime.MinValue,
            })
            .Where(entry => entry.Distance <= FateChainContinuationRadius && entry.FirstSeenUtc >= freshSpawnThreshold)
            .OrderBy(entry => entry.Distance)
            .ThenByDescending(entry => entry.Fate.PriorityScore)
            .Select(entry => entry.Fate)
            .FirstOrDefault();
    }

    private void ResumeAutomationForChainedFate(PendingFateChainState pending, FateViewModel successor)
    {
        this.SelectTrackedFate(successor, ActivityJournalOrigin.Automated, "Chain follow-up", "Selected chained follow-up FATE", copyPin: false);

        var localPlayer = this.objectTable.LocalPlayer;
        var liveSuccessorFate = this.GetLiveFateByKey(successor.Key);
        var successorDestination = liveSuccessorFate is not null
            ? this.ResolveLiveFateRouteDestination(liveSuccessorFate)
            : successor.Position;
        var arrivalThreshold = this.ResolveFateArrivalThreshold(liveSuccessorFate);
        var immediateResume = localPlayer is not null
            && this.clientState.TerritoryType == successor.TerritoryTypeRowId
            && Vector2.Distance(localPlayer.Position.ToVector2(), successorDestination.ToVector2()) <= arrivalThreshold
            && Math.Abs(localPlayer.Position.Y - successorDestination.Y) <= 30f;
        var chainDistance = Vector2.Distance(successor.Position.ToVector2(), pending.Position.ToVector2());

        this.pluginLog?.Information(
            "Detected chained FATE continuation {PreviousFate} -> {NextFate}; distance={Distance:0.0}, immediateResume={ImmediateResume}, type={FateType}",
            pending.FateName,
            successor.Name,
            chainDistance,
            immediateResume,
            successor.FateTypeLabel);

        if (immediateResume)
        {
            this.ClearAutomationSafetyLockout();
            this.activeArrival = new ActiveArrivalState(successor.Key, successor.Name, successor.TerritoryTypeRowId, successorDestination, DateTime.UtcNow);
            this.ProcessArrivalFinalization();
            return;
        }

        this.StartRouteToFate(successor, ActivityJournalOrigin.Automated, "Chained follow-up armed a route");
    }

    private bool TryCreatePendingFateChainState(FateCompletionRecord rec, out PendingFateChainState pendingState)
    {
        if (!this.TryGetTrackedFatePosition(rec.Key, out var territoryTypeRowId, out var position))
        {
            pendingState = null!;
            return false;
        }

        pendingState = new PendingFateChainState(
            rec.Key,
            rec.Name,
            territoryTypeRowId,
            position,
            rec.CompletedUtc);
        return true;
    }

    private bool TryGetTrackedFatePosition(string fateKey, out uint territoryTypeRowId, out Vector3 position)
    {
        if (this.lastSeenFates.TryGetValue(fateKey, out var lastSeen))
        {
            territoryTypeRowId = lastSeen.TerritoryTypeRowId;
            position = lastSeen.Position;
            return true;
        }

        if (this.activeFateInteraction is { } interaction && string.Equals(interaction.FateKey, fateKey, StringComparison.Ordinal))
        {
            territoryTypeRowId = interaction.TerritoryTypeRowId;
            position = interaction.Destination;
            return true;
        }

        if (this.activeArrival is { } arrival && string.Equals(arrival.FateKey, fateKey, StringComparison.Ordinal))
        {
            territoryTypeRowId = arrival.TerritoryTypeRowId;
            position = arrival.Destination;
            return true;
        }

        if (this.activeRoute is { } route && string.Equals(route.FateKey, fateKey, StringComparison.Ordinal))
        {
            territoryTypeRowId = route.TerritoryTypeRowId;
            position = route.Destination;
            return true;
        }

        territoryTypeRowId = 0;
        position = Vector3.Zero;
        return false;
    }

    private void ApplyAllPendingCompletions(
        bool trackCampaign,
        ActivityJournalOrigin origin = ActivityJournalOrigin.Manual,
        bool allowOnlineLookup = true)
    {
        if (this.configuration.DisableApplyFeature)
        {
            this.RecordManualActivity("Completions", "ApplyAllPendingCompletions blocked", "Apply feature is disabled by configuration; skipping.");
            this.pluginLog?.Information("ApplyAllPendingCompletions was blocked because DisableApplyFeature==true.");
            return;
        }
        try
        {
            var pending = this.configuration.FateCompletions.Where(c => !c.Applied).ToList();
            if (pending.Count == 0) return;

            using var activityScope = this.PushActivityContext(origin, "Completions");

            var mapping = new Dictionary<string, (FateZoneContentEntry Entry, int Count, int Previous)>(StringComparer.OrdinalIgnoreCase);
            var appliedRecords = new List<FateCompletionRecord>();

            foreach (var rec in pending)
            {
                try
                {
                    var mapped = this.MapCompletionToEntry(rec);
                    if (mapped is not null)
                    {
                        var state = this.EnsureProgressState(mapped);
                        if (!mapping.TryGetValue(mapped.ProgressKey, out var cur))
                        {
                            mapping[mapped.ProgressKey] = (mapped, 1, state.Current);
                        }
                        else
                        {
                            mapping[mapped.ProgressKey] = (cur.Entry, cur.Count + 1, cur.Previous);
                        }

                        appliedRecords.Add(rec);
                    }
                }
                catch (Exception ex)
                {
                    this.ReportRuntimeWarning("Bulk apply", $"Failed to prepare detected completion {rec.Key} for bulk apply.", ex);
                }
            }

            if (mapping.Count == 0)
            {
                // Emit diagnostics to help understand why mapping failed for the current pending set
                try
                {
                    this.pluginLog?.Information("Bulk apply mapping produced no targets. PendingCount={Count}", pending.Count);
                    foreach (var p in pending.Take(8))
                    {
                        this.pluginLog?.Information("Pending completion: Key={Key}, Name='{Name}', Territory={Territory}", p.Key, p.Name, p.TerritoryTypeRowId);
                    }

                    // Additional diagnostics: compute top-scoring catalog candidates (token-overlap)
                    try
                    {
                        foreach (var p in pending.Take(8))
                        {
                            var recTokens = new HashSet<string>(this.TokenizeFateName(p.Name ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                            var scored = FateContentCatalog.AllEntries()
                                .Select(e =>
                                {
                                    var titleTokens = new HashSet<string>(this.TokenizeFateName(e.Title ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                                    var zoneTokens = new HashSet<string>(this.TokenizeFateName(e.ZoneName ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                                    var keyTokens = new HashSet<string>(this.TokenizeFateName(((e.ProgressKey ?? string.Empty) + " " + (e.CampaignKey ?? string.Empty)).Trim()), StringComparer.OrdinalIgnoreCase);
                                    var score = recTokens.Intersect(titleTokens).Count() * 4
                                                + recTokens.Intersect(zoneTokens).Count() * 2
                                                + recTokens.Intersect(keyTokens).Count();
                                    return (Entry: e, Score: score);
                                })
                                .OrderByDescending(x => x.Score)
                                .Take(3)
                                .ToList();

                            this.pluginLog?.Information("Pending {Key} top candidates: {Candidates}", p.Key, string.Join(", ", scored.Select(s => $"{s.Entry.Title}({s.Score})")));
                        }
                    }
                    catch (Exception ex)
                    {
                        this.pluginLog?.Warning(ex, "Pending mapping diagnostics failed.");
                    }
                }
                catch { }

                if (allowOnlineLookup)
                {
                    // Attempt online lookup using previously successful sources (GamerEscape search page).
                    try
                    {
                        this.pluginLog?.Information("Attempting online lookup for pending completions.");
                        foreach (var p in pending)
                        {
                            try
                            {
                                var online = this.TryMapCompletionOnline(p);
                                if (online is not null)
                                {
                                    var state = this.EnsureProgressState(online);
                                    if (!mapping.TryGetValue(online.ProgressKey, out var cur))
                                    {
                                        mapping[online.ProgressKey] = (online, 1, state.Current);
                                    }
                                    else
                                    {
                                        mapping[online.ProgressKey] = (cur.Entry, cur.Count + 1, cur.Previous);
                                    }

                                    appliedRecords.Add(p);
                                    this.pluginLog?.Information("Online-mapped {Key} -> {ProgressKey}", p.Key, online.ProgressKey);
                                }
                            }
                            catch (Exception ex)
                            {
                                this.pluginLog?.Warning(ex, "Online mapping failed for {Key}", p.Key);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        this.pluginLog?.Warning(ex, "Online mapping attempt failed.");
                    }
                }
                else
                {
                    this.pluginLog?.Information("Skipping online lookup for automated pending completion processing.");
                }

                if (mapping.Count == 0)
                {
                    this.RecordPendingCompletionMappingWait(origin, pending, trackCampaign);
                    this.ShowToast("No ready completions could be mapped. Open pending completions to map manually.", 3500, new Vector4(0.92f, 0.42f, 0.42f, 1f));
                    return;
                }
            }

            this.ClearPendingCompletionMappingWait();
            this.RecordActivity(
                origin,
                "Completions",
                "Applying ready completions",
                $"Pending={pending.Count}, trackCampaign={trackCampaign}. CampaignTargets={mapping.Count}.");

            foreach (var kvp in mapping)
            {
                try
                {
                    this.AdjustProgress(kvp.Value.Entry, kvp.Value.Count);
                    if (trackCampaign)
                    {
                        this.TrackCampaignForEntry(kvp.Value.Entry, origin);
                    }
                }
                catch (Exception ex)
                {
                    this.ReportRuntimeWarning("Bulk apply", $"Failed to adjust progress for {kvp.Value.Entry.ProgressKey} during bulk apply.", ex);
                }
            }

            foreach (var rec in appliedRecords)
            {
                rec.Applied = true;
            }

            this.configuration.Save();

            this.lastBulkApplySnapshot = mapping.Select(k => (k.Value.Entry, k.Value.Previous)).ToList();
            this.lastBulkAppliedCompletionRecords = appliedRecords.ToList();
            this.lastBulkApplyUtc = DateTime.UtcNow;

            this.RecordActivity(
                origin,
                "Completions",
                "Bulk-applied ready completions",
                $"Applied {appliedRecords.Count} completion(s) across {mapping.Count} campaign target(s). TrackCampaign={trackCampaign}.");
            this.pluginLog?.Information(
                "Bulk-applied {Count} ready completions across {CampaignTargets} campaign target(s)",
                appliedRecords.Count,
                mapping.Count);
            this.ShowToast($"Applied {appliedRecords.Count} ready completion(s)", 3500);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "ApplyAllPendingCompletions threw");
        }
    }

    private void RecordPendingCompletionMappingWait(ActivityJournalOrigin origin, IReadOnlyList<FateCompletionRecord> pending, bool trackCampaign)
    {
        var fingerprint = string.Join('|', pending
            .OrderBy(record => record.Key, StringComparer.Ordinal)
            .Take(8)
            .Select(record => record.Key));
        var now = DateTime.UtcNow;
        if (string.Equals(this.lastPendingCompletionWaitFingerprint, fingerprint, StringComparison.Ordinal)
            && (now - this.lastPendingCompletionWaitUtc) <= TimeSpan.FromSeconds(30))
        {
            return;
        }

        this.lastPendingCompletionWaitFingerprint = fingerprint;
        this.lastPendingCompletionWaitUtc = now;
        var sample = string.Join(", ", pending.Take(3).Select(record => record.Name));
        this.RecordActivity(
            origin,
            "Completions",
            "Pending completions waiting for mapping",
            $"Pending={pending.Count}, trackCampaign={trackCampaign}. Sample={sample}.");
    }

    // Try to map a pending completion by looking up the detected name on known web sources
    // (primary: GamerEscape search pages) and matching discovered zone text to catalog entries.
    private FateZoneContentEntry? TryMapCompletionOnline(FateCompletionRecord rec)
    {
        try
        {
            var name = rec?.Name ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name)) return null;

            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(6);

            var query = Uri.EscapeDataString(name);
            var searchUrl = $"https://www.gamerescape.com/?s={query}";
            var resp = client.GetAsync(searchUrl).GetAwaiter().GetResult();
            if (!resp.IsSuccessStatusCode) return null;

            var html = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (string.IsNullOrEmpty(html)) return null;

            // Collect distinct zone names from the catalog and look for them in the search result HTML
            var zones = FateContentCatalog.AllEntries()
                .Select(e => e.ZoneName)
                .Where(z => !string.IsNullOrEmpty(z))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var candidatesZones = new List<string>();
            foreach (var z in zones)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(z) && html.IndexOf(z, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        candidatesZones.Add(z);
                    }
                }
                catch { }
            }

            if (candidatesZones.Count == 0)
            {
                return null;
            }

            // For each discovered zone, try to pick best entry by fuzzy similarity
            var nameNorm = NormalizeForMatching(name);
            foreach (var zone in candidatesZones)
            {
                var entries = FateContentCatalog.ForZone(zone);
                var fuzzy = entries
                    .Select(e => (
                        Entry: e,
                        Score: Math.Max(NormalizedSimilarity(nameNorm, e.Title ?? string.Empty),
                            Math.Max(NormalizedSimilarity(nameNorm, e.ZoneName ?? string.Empty),
                                NormalizedSimilarity(nameNorm, ((e.ProgressKey ?? string.Empty) + " " + (e.CampaignKey ?? string.Empty)).Trim())))))
                    .OrderByDescending(x => x.Score)
                    .ToList();

                if (fuzzy.Count > 0 && fuzzy[0].Score >= 0.35)
                {
                    return fuzzy[0].Entry;
                }
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "TryMapCompletionOnline threw for {Key}", rec?.Key ?? "<null>");
        }

        return null;
    }

    private void ClearPendingCompletionMappingWait()
    {
        this.lastPendingCompletionWaitFingerprint = null;
        this.lastPendingCompletionWaitUtc = DateTime.MinValue;
    }

    private void ShowToast(string message, int durationMs = 3000, Vector4? color = null)
    {
        try
        {
            if (string.IsNullOrEmpty(message)) return;
            this.toastMessage = message;
            this.toastExpirationUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(200, durationMs));
            this.toastColor = color ?? new Vector4(0.2f, 0.6f, 1f, 1f);
        }
        catch (Exception ex)
        {
            this.ReportRuntimeWarning("UI", "ShowToast failed.", ex);
        }
    }

    private void DrawToastOverlay()
    {
        try
        {
            if (string.IsNullOrEmpty(this.toastMessage)) return;
            if (DateTime.UtcNow > this.toastExpirationUtc)
            {
                this.toastMessage = null;
                return;
            }

            ImGui.SetNextWindowBgAlpha(0.8f);
            var io = ImGui.GetIO();
            var pos = new Vector2(io.DisplaySize.X - 24f, 20f);
            ImGui.SetNextWindowPos(pos, ImGuiCond.Always, new Vector2(1f, 0f));
            var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
            ImGui.Begin("iFateToast", flags);
            ImGui.TextColored(this.toastColor, this.toastMessage);
            ImGui.End();
        }
        catch (Exception ex)
        {
            this.ReportRuntimeWarning("UI", "DrawToastOverlay failed.", ex);
        }
    }

    private void UndoLastBulkApply()
    {
        if (this.lastBulkApplySnapshot is null || this.lastBulkApplySnapshot.Count == 0) return;

        try
        {
            foreach (var change in this.lastBulkApplySnapshot)
            {
                try
                {
                    this.SetProgress(change.Entry, change.Previous);
                }
                catch (Exception ex)
                {
                    this.ReportRuntimeWarning("Bulk apply", $"Failed to restore progress for {change.Entry.ProgressKey} while undoing bulk apply.", ex);
                }
            }

            foreach (var rec in this.lastBulkAppliedCompletionRecords ?? [])
            {
                rec.Applied = false;
            }

            this.configuration.Save();
            this.pluginLog?.Information(
                "Undid last bulk apply of {Count} change(s)",
                this.lastBulkApplySnapshot.Count);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "UndoLastBulkApply threw");
        }
        finally
        {
            this.lastBulkApplySnapshot = null;
            this.lastBulkAppliedCompletionRecords = null;
            this.lastBulkApplyUtc = DateTime.MinValue;
        }
    }

    private bool TryBuildMapLink(FateViewModel fate, out uint mapId, out Vector2 mapCoordinates, out MapLinkPayload mapLink)
        => this.TryBuildMapLink(fate.TerritoryTypeRowId, fate.Position, out mapId, out mapCoordinates, out mapLink);

    private IEnumerable<AetheryteRouteHint> EnumerateAetheryteHints(uint territoryTypeRowId)
    {
        var aetheryteSheet = this.dataManager.GetExcelSheet<Aetheryte>();
        var placeNameSheet = this.dataManager.GetExcelSheet<PlaceName>();
        if (aetheryteSheet is null || placeNameSheet is null)
        {
            yield break;
        }

        foreach (var entry in this.aetheryteList)
        {
            if (entry.TerritoryId != territoryTypeRowId
                || entry.AetheryteData.RowId == 0
                || entry.IsApartment
                || entry.IsSharedHouse
                || entry.SubIndex != 0)
            {
                continue;
            }

            var aetheryte = aetheryteSheet.FirstOrDefault(row => row.RowId == entry.AetheryteData.RowId);
            if (aetheryte.RowId != entry.AetheryteData.RowId || !aetheryte.IsAetheryte)
            {
                continue;
            }

            var placeName = placeNameSheet.FirstOrDefault(row => row.RowId == aetheryte.PlaceName.RowId);
            var name = placeName.RowId == aetheryte.PlaceName.RowId
                ? placeName.Name.ToString()
                : $"Aetheryte {entry.AetheryteId}";
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var aetheryteWorld = new Vector2(aetheryte.AetherstreamX, aetheryte.AetherstreamY);
            yield return new AetheryteRouteHint(
                entry.AetheryteId,
                territoryTypeRowId,
                name,
                aetheryteWorld,
                0f,
                entry.GilCost,
                entry.IsFavourite,
                $"/teleport \"{name.Replace("\"", string.Empty)}\"");
        }
    }

    private AetheryteRouteHint? GetPreferredAetheryteHint(string zoneName)
    {
        var territoryTypeRowId = this.ResolveTerritoryTypeRowId(zoneName);
        if (territoryTypeRowId == 0)
        {
            return null;
        }

        var candidates = this.EnumerateAetheryteHints(territoryTypeRowId).ToArray();
        if (candidates.Length == 0)
        {
            return null;
        }

        var center = new Vector2(
            candidates.Average(candidate => candidate.WorldPosition.X),
            candidates.Average(candidate => candidate.WorldPosition.Y));

        return candidates
            .OrderBy(candidate => Vector2.DistanceSquared(candidate.WorldPosition, center))
            .ThenByDescending(candidate => candidate.IsFavourite)
            .ThenBy(candidate => candidate.GilCost)
            .ThenBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase)
            .First();
    }

    private AetheryteRouteHint? GetNearestAetheryteHint(FateViewModel fate)
        => this.GetNearestAetheryteHint(fate.TerritoryTypeRowId, fate.Position);

    private AetheryteRouteHint? GetNearestAetheryteHint(uint territoryTypeRowId, Vector3 destination)
    {
        var destinationWorld = new Vector2(destination.X, destination.Z);
        AetheryteRouteHint? best = null;

        foreach (var hint in this.EnumerateAetheryteHints(territoryTypeRowId))
        {
            var candidate = hint with { WorldDistance = Vector2.Distance(destinationWorld, hint.WorldPosition) };

            if (best is null
                || candidate.WorldDistance < best.WorldDistance
                || (Math.Abs(candidate.WorldDistance - best.WorldDistance) < 0.5f && candidate.GilCost < best.GilCost)
                || (Math.Abs(candidate.WorldDistance - best.WorldDistance) < 0.5f && candidate.GilCost == best.GilCost && candidate.IsFavourite && !best.IsFavourite))
            {
                best = candidate;
            }
        }

        return best;
    }

    private string BuildRouteSummary(FateViewModel fate)
    {
        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return "Location details are waiting for your local player position.";
        }

        var heading = GetDirectionLabel(localPlayer.Position, fate.Position);
        var nearestAetheryte = this.GetNearestAetheryteHint(fate);
        var routePlan = this.AssessRouteStartPlan(fate);
        if (routePlan.Mode == RouteStartMode.Unreachable)
        {
            return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away, but it is in another territory and no unlocked aetheryte was found there for automatic routing.";
        }

        if (routePlan.Mode == RouteStartMode.TeleportRequired && nearestAetheryte is not null)
        {
            return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away. Best route is to teleport to {nearestAetheryte.Name} first, then move roughly {routePlan.TeleportDistance:0}y to the FATE.";
        }

        if (routePlan.Mode == RouteStartMode.TeleportPreferred && nearestAetheryte is not null)
        {
            return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away. Route will prefer a teleport to {nearestAetheryte.Name}; that trims the remaining run to about {routePlan.TeleportDistance:0}y.";
        }

        if (nearestAetheryte is null)
        {
            return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away, with the engagement window currently at {fate.ProgressLabel}.";
        }

        return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away. Nearest unlocked aetheryte is {nearestAetheryte.Name}, roughly {nearestAetheryte.WorldDistance:0}y from the FATE for {nearestAetheryte.GilCost} gil.";
    }

    private static string BuildManualPinCode(FateViewModel fate)
        => $"Manual pin: T{fate.TerritoryTypeRowId}  |  X {fate.Position.X:0.0}  Z {fate.Position.Z:0.0}";

    private string BuildEngageSummary(FateViewModel fate)
    {
        if (fate.TimeRemainingSeconds <= 90)
        {
            return "Last-call window: move immediately if you want credit before it collapses.";
        }

        if (fate.ProgressRatio <= 0.20f)
        {
            return "Fresh window: ideal if you want full contribution and a cleaner entry into the pull.";
        }

        if (fate.ProgressRatio >= 0.85f)
        {
            return "Late-stage window: still worth pushing if you are already close, but expect a short finish.";
        }

        if (fate.HasBonus)
        {
            return "Bonus window: strong pick for shared farming or a quick zone sweep.";
        }

        return this.BuildPartyPlan(fate);
    }

    private string BuildPartyPlan(FateViewModel fate)
    {
        var partySize = this.GetPartySize();
        if (!this.configuration.EnablePartyAwareRouting || partySize <= 1)
        {
            return "Party plan: solo weighting is active, so proximity and timer pressure are leading the route.";
        }

        if (partySize >= 6)
        {
            return fate.IsLikelyBoss || fate.HasBonus
                ? $"Party plan: group size {partySize} can hard-pivot into this pull for fast clear speed."
                : $"Party plan: group size {partySize} may clear this quickly, but bonus or boss windows still deserve first call if they appear nearby.";
        }

        return fate.IsFarmPriority
            ? $"Party plan: group size {partySize} fits a tidy farm lane here, especially if you want steady contribution over brute-force speed."
            : $"Party plan: group size {partySize} keeps this viable, but the route still values cleaner bonus and boss opportunities above it.";
    }

    private string BuildZoneTrendLabel(ZoneSnapshot snapshot)
    {
        var averageLive = ComputeAverage(snapshot.TotalLiveFatesObserved, snapshot.ObservationCount);
        var highUrgencyRatio = ComputeRatio(snapshot.HighUrgencyObservations, snapshot.ObservationCount);
        var farmRatio = ComputeRatio(snapshot.FarmPriorityObservations, snapshot.ObservationCount);

        if (highUrgencyRatio >= 1.5f)
        {
            return "Trend: surging, with frequent hot or last-call windows.";
        }

        if (farmRatio >= 1.5f)
        {
            return "Trend: farm-rich, with repeated stable routing opportunities.";
        }

        if (averageLive >= 3.0f)
        {
            return "Trend: busy zone, with steady multi-FATE activity.";
        }

        return "Trend: calm zone, better suited to selective routing than constant chaining.";
    }
    private static string BuildShortReason(FateViewModel fate)
    {
        if (fate.HasBonus)
        {
            return "bonus lane";
        }

        if (fate.IsLikelyBoss)
        {
            return "boss-style pull";
        }

        if (fate.IsNearest)
        {
            return "closest live target";
        }

        if (fate.TimeRemainingSeconds <= 120)
        {
            return "short timer";
        }

        return "solid farm window";
    }

    private static Vector4 GetFateTypeColor(FateBehaviorType behavior)
        => behavior switch
        {
            FateBehaviorType.BossCombat => new Vector4(0.98f, 0.56f, 0.42f, 1f),
            FateBehaviorType.DefenseObjective => new Vector4(0.95f, 0.82f, 0.42f, 1f),
            FateBehaviorType.EscortObjective => new Vector4(0.62f, 0.82f, 0.98f, 1f),
            FateBehaviorType.InteractionObjective => new Vector4(0.70f, 0.92f, 0.70f, 1f),
            FateBehaviorType.CollectionObjective => new Vector4(0.82f, 0.70f, 0.96f, 1f),
            _ => new Vector4(0.76f, 0.76f, 0.82f, 1f),
        };

    private static string BuildTagLine(FateViewModel fate)
    {
        var tags = new List<string>();
        if (fate.IsNearest)
        {
            tags.Add("Nearest");
        }

        if (fate.HasBonus)
        {
            tags.Add("Bonus");
        }

        if (fate.IsLikelyBoss)
        {
            tags.Add("Likely boss");
        }

        if (fate.IsFarmPriority)
        {
            tags.Add("Farm priority");
        }

        return string.Join("  |  ", tags);
    }

    private static string FormatSeenAgo(DateTime lastSeenUtc)
    {
        var span = DateTime.UtcNow - lastSeenUtc;
        if (span.TotalMinutes < 1)
        {
            return "just now";
        }

        if (span.TotalHours < 1)
        {
            return $"{Math.Max(1, (int)span.TotalMinutes)}m ago";
        }

        return $"{Math.Max(1, (int)span.TotalHours)}h ago";
    }

    private int GetPartySize()
    {
        var count = 0;
        foreach (var member in this.partyList)
        {
            if (member.GameObject is not null)
            {
                count++;
            }
        }

        return Math.Max(1, count);
    }

    private static float ComputeAverage(int total, int count)
        => count <= 0 ? 0f : (float)total / count;

    private static string ComputePercent(int total, int count)
    {
        if (count <= 0)
        {
            return "0%";
        }

        return $"{(total * 100f / count):0}%";
    }

    private static float ComputeRatio(int total, int count)
        => count <= 0 ? 0f : (float)total / count;
    private static bool IsLikelyBossFate(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        if (BossFateNameOverrides.Contains(name.Trim()))
        {
            return true;
        }

        var normalized = name.ToLowerInvariant();
        foreach (var hint in BossNameHints)
        {
            if (normalized.Contains(hint))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFarmPriority(bool hasBonus, float distance, float progressPercent, long timeRemainingSeconds, bool isLikelyBoss)
    {
        if (hasBonus)
        {
            return true;
        }

        if (isLikelyBoss && timeRemainingSeconds > 180)
        {
            return true;
        }

        return distance <= 1400f && progressPercent <= 85f && timeRemainingSeconds >= 150;
    }

    private static int ComputePriorityScore(bool hasBonus, float distance, float progressPercent, long timeRemainingSeconds, bool isLikelyBoss, bool isFarmPriority, bool preferFarmPriority, bool partyAware, int partySize)
    {
        var score = 0;

        if (hasBonus)
        {
            score += 40;
        }

        if (isLikelyBoss)
        {
            score += 18;
        }

        if (isFarmPriority)
        {
            score += preferFarmPriority ? 22 : 10;
        }

        if (timeRemainingSeconds <= 90)
        {
            score += 26;
        }
        else if (timeRemainingSeconds <= 240)
        {
            score += 16;
        }
        else if (timeRemainingSeconds <= 480)
        {
            score += 8;
        }

        if (distance <= 300f)
        {
            score += 24;
        }
        else if (distance <= 900f)
        {
            score += 16;
        }
        else if (distance <= 1800f)
        {
            score += 8;
        }

        if (progressPercent is >= 10f and <= 80f)
        {
            score += 12;
        }
        else if (progressPercent >= 95f)
        {
            score -= 10;
        }

        return score;
    }

    private static string GetUrgencyLabel(int priorityScore, long timeRemainingSeconds, float progressPercent, bool hasBonus)
    {
        if (timeRemainingSeconds <= 90 || progressPercent >= 90f)
        {
            return "Last call";
        }

        if (hasBonus || priorityScore >= 80)
        {
            return "Hot";
        }

        if (priorityScore >= 55)
        {
            return "Active";
        }

        if (priorityScore >= 32)
        {
            return "Watch";
        }

        return "Low";
    }

    private static Vector4 GetUrgencyColor(string urgencyLabel)
        => urgencyLabel switch
        {
            "Last call" => new Vector4(0.98f, 0.45f, 0.38f, 1f),
            "Hot" => new Vector4(0.95f, 0.82f, 0.42f, 1f),
            "Active" => new Vector4(0.56f, 0.84f, 0.56f, 1f),
            "Watch" => new Vector4(0.60f, 0.74f, 0.94f, 1f),
            _ => new Vector4(0.70f, 0.70f, 0.76f, 1f),
        };

    private static string GetDirectionLabel(Vector3 from, Vector3 to)
    {
        var dx = to.X - from.X;
        var dz = to.Z - from.Z;

        if (MathF.Abs(dx) < 0.01f && MathF.Abs(dz) < 0.01f)
        {
            return "here";
        }

        var angle = MathF.Atan2(dx, -dz);
        var normalized = angle < 0f ? angle + (MathF.PI * 2f) : angle;
        var sector = (int)MathF.Round(normalized / (MathF.PI / 4f)) % 8;

        return sector switch
        {
            0 => "north",
            1 => "north-east",
            2 => "east",
            3 => "south-east",
            4 => "south",
            5 => "south-west",
            6 => "west",
            _ => "north-west",
        };
    }

    private static string FormatTimeRemaining(long seconds)
    {
        if (seconds <= 0)
        {
            return "Done";
        }

        var minutes = seconds / 60;
        var remainder = seconds % 60;
        return minutes > 0 ? $"{minutes}m {remainder:00}s" : $"{remainder}s";
    }

    private static string NormalizeFateStateLabel(string? rawLabel, float progressPercent, long timeRemainingSeconds)
    {
        var trimmedLabel = rawLabel?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmedLabel)
            && trimmedLabel.Any(character => !char.IsDigit(character) && character != '-'))
        {
            return trimmedLabel;
        }

        if (timeRemainingSeconds <= 0 || progressPercent >= 100f)
        {
            return "Ended";
        }

        if (progressPercent <= 0f)
        {
            return "Preparation";
        }

        if (progressPercent >= 95f)
        {
            return "WaitingForEnd";
        }

        return "Running";
    }

    private sealed record FateViewModel(
        string Key,
        uint TerritoryTypeRowId,
        string Name,
        string ZoneName,
        FateBehaviorType Behavior,
        string FateTypeLabel,
        string LevelText,
        float ProgressRatio,
        string ProgressLabel,
        string TimeRemainingLabel,
        string DistanceLabel,
        string StateLabel,
        float Distance,
        bool HasBonus,
        bool IsLikelyBoss,
        bool IsFarmPriority,
        int PriorityScore,
        string UrgencyLabel,
        Vector4 UrgencyColor,
        long TimeRemainingSeconds,
        float ProgressPercent,
        Vector3 Position,
        bool IsNearest);

    private sealed record PendingFateChainState(
        string FateKey,
        string FateName,
        uint TerritoryTypeRowId,
        Vector3 Position,
        DateTime CompletedUtc);

    private sealed record PostFateMountState(
        string FateKey,
        string FateName,
        DateTime ArmedUtc,
        DateTime LastAttemptUtc);

    private sealed record ManualTeleportState(
        AetheryteRouteHint TeleportHint,
        DateTime StartedUtc,
        Vector3 StartPosition);

    private static string BuildFateKey(IFate fate)
        => $"{fate.TerritoryType.RowId}:{fate.Name}:{fate.Level}:{fate.Position.X:0}:{fate.Position.Z:0}";

    private sealed record AetheryteRouteHint(uint AetheryteId, uint TerritoryTypeRowId, string Name, Vector2 WorldPosition, float WorldDistance, uint GilCost, bool IsFavourite, string TeleportCommand);

    private sealed record CampaignProgress(int Current, int Target, string ProgressLabel)
    {
        public float Ratio => Target <= 0 ? 0f : Math.Clamp((float)Current / Target, 0f, 1f);
    }

    private static string NormalizeLookupText(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "");
    }

    private string ExtractSheetText<T>(T row, params string[] fieldNames) where T : struct
    {
        foreach (var fieldName in fieldNames)
        {
            try
            {
                var prop = typeof(T).GetProperty(fieldName);
                if (prop is not null)
                {
                    var value = prop.GetValue(row)?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(value)) return value;
                }
            }
            catch { }
        }
        return string.Empty;
    }
}












































