using Dalamud.Data;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Inventory;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using iFate.Services;
using iFate.Services.Persistence;
using iFate.Windows;

namespace iFate;

public sealed class Plugin : IDalamudPlugin, IAsyncDisposable
{
    public const string CommandName = "/ifate";

    private readonly CancellationTokenSource lifetime = new();
    private readonly IFramework framework;
    private Task startupMaintenance = Task.CompletedTask;
    private Task repositoryStartup = Task.CompletedTask;
    private int disposeStarted;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commandManager;
    private readonly WindowSystem windowSystem = new("iFate");
    private readonly IPluginLog basePluginLog;
    private readonly RuntimeDiagnostics diagnostics;
    private readonly RuntimeFaultRecorder faultRecorder;
    private readonly ActivityJournal activityJournal;
    private readonly CombatLearningStore combatLearningStore;
    private readonly MainWindow mainWindow;
    private readonly FarmingRankProgress farmingRankProgress;
    private readonly FateRewardObserver fateRewardObserver;
    private readonly FateHudOverlay fateHudOverlay;
    private FateAutomationService fateAutomation;
    private MovementAutomationService movementAutomation;
    private RoutePlannerService routePlanner;
    private SightingsService sightings;
    private NativeCombatService nativeCombat;
    private readonly SelfAuditService selfAuditService;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IFramework framework,
        IPluginLog pluginLog,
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
        ITextureProvider textureProvider,
        IGameInteropProvider gameInterop,
        IAddonLifecycle addonLifecycle)
    {
        using var startup = new StartupCleanup(ex => pluginLog.Error(ex, "iFate startup rollback failed."));
        startup.Add(this.lifetime.Dispose);
        startup.Add(() => { Volatile.Write(ref this.disposeStarted, 1); this.lifetime.Cancel(); });
        this.framework = framework;
        this.pluginInterface = pluginInterface;
        this.commandManager = commandManager;
        this.basePluginLog = pluginLog;
        this.Configuration = this.pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.Configuration.Initialize(this.pluginInterface);
        if (this.Configuration.ManagedFarmingRunWasActive)
        {
            // Never resume a managed run as unbounded legacy farming after a reload or crash.
            this.Configuration.EnableContinuousFateAutomation = false;
            this.Configuration.ManagedFarmingRunWasActive = false;
            this.Configuration.Save();
            pluginLog.Information("Interrupted farming run left stopped; start a new run to re-establish its goals and counters.");
        }
        this.ApplyEmergencySafeMode(pluginLog);
        this.combatLearningStore = new CombatLearningStore(this.pluginInterface.ConfigDirectory.FullName);
        this.diagnostics = new RuntimeDiagnostics();
        startup.Add(this.diagnostics.Dispose);
        this.faultRecorder = new RuntimeFaultRecorder(
            Path.Combine(this.pluginInterface.ConfigDirectory.FullName, "error-logs"), this.diagnostics,
            ex => this.basePluginLog.Error(ex, "iFate persistent error log could not be written."));
        startup.Add(this.faultRecorder.Dispose);
        pluginLog.Information("iFate persistent error logging enabled: {Directory}", this.faultRecorder.DirectoryPath);

        this.activityJournal = new ActivityJournal(
            this.pluginInterface.ConfigDirectory.FullName,
            new DefaultPluginLogAdapter(pluginLog),
            this.Configuration.ActivityJournalRetentionHours,
            this.Configuration.EncryptActivityJournal);
        startup.Add(this.activityJournal.Dispose);
        var reportingPluginLog = new ReportingPluginLog(pluginLog, this.diagnostics, this.activityJournal, "iFate");

        this.mainWindow = new MainWindow(new MainWindowDependencies(
            this.Configuration,
            this.combatLearningStore,
            fateTable,
            clientState,
            playerState,
            objectTable,
            partyList,
            dataManager,
            aetheryteList,
            chatGui,
            gameGui,
            namePlateGui,
            targetManager,
            unlockState,
            condition,
            gameInventory,
            commandManager,
            framework,
            pluginInterface,
            reportingPluginLog,
            textureProvider,
            this.diagnostics,
            this.activityJournal));
        startup.Add(this.mainWindow.Dispose);
        this.mainWindow.BindFarmingLifecycle(addonLifecycle);

        this.farmingRankProgress = new FarmingRankProgress(gameInterop, framework, clientState, playerState, pluginLog);
        startup.Add(this.farmingRankProgress.Dispose);
        this.mainWindow.BindFarmingRanks(this.farmingRankProgress);
        this.fateRewardObserver = new FateRewardObserver(addonLifecycle, framework, clientState, playerState, pluginLog, this.mainWindow.RecordNativeFateReward,
            Path.Combine(this.pluginInterface.ConfigDirectory.FullName, "native-gold-receipts.json"));
        startup.Add(this.fateRewardObserver.Dispose);
        this.mainWindow.BindNativeFateRewards(this.fateRewardObserver);

        this.fateAutomation = new FateAutomationService(
            this.mainWindow,
            this.FateContext,
            objectTable,
            clientState,
            condition,
            reportingPluginLog,
            playerState,
            targetManager,
            this.Configuration,
            this.combatLearningStore,
            this.activityJournal);

        this.movementAutomation = new MovementAutomationService(
            this.mainWindow,
            pluginInterface,
            reportingPluginLog);

        this.routePlanner = new RoutePlannerService(this.mainWindow);
        this.sightings = new SightingsService(this.mainWindow);
        this.nativeCombat = new NativeCombatService(this.mainWindow);
        this.mainWindow.BindAutomationServices(new MainWindowAutomationServices(
            this.fateAutomation,
            this.movementAutomation,
            this.routePlanner,
            this.sightings,
            this.nativeCombat));

        this.selfAuditService = new SelfAuditService(this.pluginInterface, this.diagnostics, this.activityJournal, this.Configuration, reportingPluginLog);
        this.mainWindow.BindSelfAuditService(this.selfAuditService);
        this.windowSystem.AddWindow(this.mainWindow);

        this.fateHudOverlay = new FateHudOverlay(this.Configuration, reportingPluginLog, textureProvider, this.mainWindow.ActivateQuickFate,
            this.mainWindow.StartQuickFarming, this.mainWindow.StopQuickFarming);
        this.windowSystem.AddWindow(this.fateHudOverlay);

        this.commandManager.AddHandler(CommandName, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open iFate. Farming: start | pause | resume | stop | stop soft.",
            ShowInHelp = true,
        });
        startup.Add(() => this.commandManager.RemoveHandler(CommandName));
        startup.Add(() =>
        {
            this.pluginInterface.UiBuilder.Draw -= this.DrawUi;
            this.pluginInterface.UiBuilder.OpenConfigUi -= this.OpenConfigUi;
            this.pluginInterface.UiBuilder.OpenMainUi -= this.OpenMainUi;
            this.diagnostics.DiagnosticReported -= this.OnDiagnosticReported;
            AppDomain.CurrentDomain.UnhandledException -= this.OnUnhandledException;
            TaskScheduler.UnobservedTaskException -= this.OnUnobservedTaskException;
        });

        this.pluginInterface.UiBuilder.Draw += this.DrawUi;
        this.pluginInterface.UiBuilder.OpenConfigUi += this.OpenConfigUi;
        this.pluginInterface.UiBuilder.OpenMainUi += this.OpenMainUi;
        this.diagnostics.DiagnosticReported += this.OnDiagnosticReported;
        AppDomain.CurrentDomain.UnhandledException += this.OnUnhandledException;
        TaskScheduler.UnobservedTaskException += this.OnUnobservedTaskException;

        this.activityJournal.Record(ActivityJournalOrigin.System, "Lifecycle", "Plugin loaded", $"Command {CommandName} ready.");
        reportingPluginLog.Information("iFate loaded.");
        _ = framework.RunOnFrameworkThread(() =>
        {
            if (Volatile.Read(ref this.disposeStarted) == 0) pluginLog.Information("{IconStatus}", InstallerIconCache.Refresh(pluginInterface));
        });
        pluginLog.Information("{MigrationStatus}", NormalPluginInstaller.DisableLegacyDevLocations(pluginInterface));
        this.repositoryStartup = LocalRepositoryHost.EnsureAsync(pluginInterface, framework, pluginLog, this.lifetime.Token);
        this.startupMaintenance = this.RunStartupMaintenanceAsync(reportingPluginLog, this.lifetime.Token);
        startup.Commit();
    }

    private async Task RunStartupMaintenanceAsync(IPluginLog log, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellation).ConfigureAwait(false);
            await this.framework.RunOnFrameworkThread(() =>
            {
                if (!cancellation.IsCancellationRequested) this.RunDeferredStartupMaintenance(log);
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) { if (!cancellation.IsCancellationRequested) log.Warning(ex,"Deferred startup maintenance failed."); }
    }

    public string Name => "iFate";

    public Configuration Configuration { get; }

    internal FateInteractionContext FateContext { get; } = new FateInteractionContext();

    private void ApplyEmergencySafeMode(IPluginLog pluginLog)
    {
        var changed = false;
        if (this.Configuration.EnableDebugDetails) { this.Configuration.EnableDebugDetails = false; changed = true; }
        if (this.Configuration.AutoApplyMappedCompletions) { this.Configuration.AutoApplyMappedCompletions = false; changed = true; }
        if (this.Configuration.EnablePeriodicSelfAudit) { this.Configuration.EnablePeriodicSelfAudit = false; changed = true; }

        if (!changed)
        {
            return;
        }

        this.Configuration.Save();
        pluginLog.Warning("Emergency safe mode applied: pending completion auto-apply, debug diagnostics, and self-audit were disabled. Journal privacy and retention preferences were preserved.");
    }

    private void ReportStartupMigrationFailure(IPluginLog pluginLog, string operation, Exception exception)
    {
        pluginLog.Warning(exception, "{Operation} failed during startup: {Message}", operation, exception.Message);
        try
        {
            this.activityJournal.Record(
                ActivityJournalOrigin.System,
                "Startup",
                $"{operation} failed",
                exception.Message);
        }
        catch (Exception journalException)
        {
            pluginLog.Warning(journalException, "Failed to record startup migration failure for {Operation}.", operation);
        }
    }

    private void RunDeferredStartupMaintenance(IPluginLog pluginLog)
    {
        try
        {
            this.combatLearningStore.Migrate(this.Configuration.LearningDatabase, onMigrated: () => { this.Configuration.LearningDatabase.Clear(); this.Configuration.Save(); });
        }
        catch (Exception ex)
        {
            this.ReportStartupMigrationFailure(pluginLog, "Combat learning migration", ex);
        }

        if (this.Configuration.EncryptActivityJournal)
        {
            try
            {
                this.activityJournal.MigrateToEncrypted(this.Configuration.EncryptActivityJournal);
            }
            catch (Exception ex)
            {
                this.ReportStartupMigrationFailure(pluginLog, "Activity journal encryption migration", ex);
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref this.disposeStarted, 1) != 0) return;
        void Clean(Action cleanup)
        {
            try { cleanup(); }
            catch (Exception ex)
            {
                try { this.basePluginLog.Error(ex, "iFate unload cleanup failed; continuing remaining cleanup."); }
                catch { /* Continue cleanup even when the host logger is unavailable. */ }
            }
        }
        Clean(this.lifetime.Cancel);
        this.diagnostics.DiagnosticReported -= this.OnDiagnosticReported;
        AppDomain.CurrentDomain.UnhandledException -= this.OnUnhandledException;
        TaskScheduler.UnobservedTaskException -= this.OnUnobservedTaskException;
        this.pluginInterface.UiBuilder.Draw -= this.DrawUi;
        this.pluginInterface.UiBuilder.OpenConfigUi -= this.OpenConfigUi;
        this.pluginInterface.UiBuilder.OpenMainUi -= this.OpenMainUi;
        this.commandManager.RemoveHandler(CommandName);
        this.windowSystem.RemoveAllWindows();
        Clean(this.fateRewardObserver.Dispose);
        Clean(this.farmingRankProgress.Dispose);
        Clean(this.mainWindow.Dispose);
        Clean(this.diagnostics.Dispose);
        Clean(() => this.activityJournal.Record(ActivityJournalOrigin.System, "Lifecycle", "Plugin unloaded"));
        Clean(this.activityJournal.Dispose);
        Clean(() => _ = this.faultRecorder.Complete());
    }

    public async ValueTask DisposeAsync()
    {
        if (Volatile.Read(ref this.disposeStarted) != 0) return;
        this.lifetime.Cancel();
        try
        {
            await Task.WhenAll(this.startupMaintenance, this.repositoryStartup).ConfigureAwait(false);
        }
        finally
        {
            // MainWindow releases native actions, navigation and provider sessions too.
            // Detaching only the achievement hook here left that work on a pool thread.
            await this.framework.RunOnFrameworkThread(this.Dispose).ConfigureAwait(false);
            await this.faultRecorder.DisposeAsync().ConfigureAwait(false);
            this.lifetime.Dispose();
        }
    }

    private void OnCommand(string command, string arguments)
    {
        var arg = (arguments ?? string.Empty).Trim();
        if (this.mainWindow.HandleFarmingCommand(arg)) return;
        // Support a debug command to emit a stop snapshot for testing
        if (string.Equals(arg, "stop_snapshot", StringComparison.OrdinalIgnoreCase)
            || string.Equals(arg, "stop-snapshot", StringComparison.OrdinalIgnoreCase)
            || string.Equals(arg, "snapshot", StringComparison.OrdinalIgnoreCase)
            || string.Equals(arg, "stopsnap", StringComparison.OrdinalIgnoreCase))
        {
            this.activityJournal.Record(ActivityJournalOrigin.Manual, "StopSnapshot", "Triggered stop snapshot via command", arg);
            try
            {
                this.mainWindow.TriggerStopSnapshot("command");
            }
            catch (Exception ex)
            {
                this.basePluginLog?.Warning(ex, "OnCommand: TriggerStopSnapshot failed");
            }

            return;
        }
        if (string.Equals(arg, "audit", StringComparison.OrdinalIgnoreCase))
        {
            var path = this.selfAuditService.RunAudit();
            this.activityJournal.Record(ActivityJournalOrigin.Manual, "SelfAudit", "Manual audit run", path);
            return;
        }

        if (string.Equals(arg, "helper", StringComparison.OrdinalIgnoreCase))
        {
            this.Configuration.ShowHudOverlay = true;
            this.Configuration.Save();
            return;
        }

        if (string.Equals(arg, "hud", StringComparison.OrdinalIgnoreCase))
        {
            this.Configuration.ShowHudOverlay = !this.Configuration.ShowHudOverlay;
            this.Configuration.Save();
            this.activityJournal.Record(ActivityJournalOrigin.Manual, "UI", "Toggled HUD overlay", this.Configuration.ShowHudOverlay.ToString());
            return;
        }

        this.activityJournal.Record(ActivityJournalOrigin.Manual, "UI", "Opened main window from command", string.IsNullOrWhiteSpace(arguments) ? null : arguments.Trim());
        this.mainWindow.IsOpen = true;
    }

    private void DrawUi()
    {
        try
        {
            this.fateHudOverlay.UpdateSnapshot(this.mainWindow.GetHudOverlaySnapshot());
            this.windowSystem.Draw();
        }
        catch (Exception ex)
        {
            this.diagnostics.ReportError("UI", "Top-level plugin draw failed.", ex, mirrorToExternalLog: true);
        }
    }

    private void OpenConfigUi()
    {
        this.activityJournal.Record(ActivityJournalOrigin.Manual, "UI", "Opened config UI");
        this.mainWindow.IsOpen = true;
    }

    private void OpenMainUi()
    {
        this.activityJournal.Record(ActivityJournalOrigin.Manual, "UI", "Opened main UI");
        this.mainWindow.IsOpen = true;
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs args)
    {
        if (args.ExceptionObject is Exception exception && IsOwnedException(exception))
        {
            this.diagnostics.ReportError("Runtime", "Unhandled plugin exception.", exception, mirrorToExternalLog: true);
            return;
        }

    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs args)
    {
        if (!IsOwnedException(args.Exception)) return;
        this.diagnostics.ReportError("Tasks", "Unobserved task exception.", args.Exception, mirrorToExternalLog: true);
        args.SetObserved();
    }

    private static bool IsOwnedException(Exception exception)
    {
        if (exception is AggregateException aggregate) return aggregate.InnerExceptions.All(IsOwnedException);
        var frames = new System.Diagnostics.StackTrace(exception).GetFrames();
        return frames.Any(frame => frame.GetMethod()?.DeclaringType?.Assembly.GetName().Name
            is "iFate" or "iFate.Core" or "iFate.Runtime");
    }

    private void OnDiagnosticReported(object? sender, RuntimeDiagnosticReportedEventArgs args)
    {
        var entry = args.Entry;
        this.activityJournal.Record(
            ActivityJournalOrigin.System,
            "Diagnostics",
            $"{entry.Severity}: {entry.Source}: {entry.Message}",
            entry.Details,
            fateName: entry.Source);

        if (!args.MirrorToExternalLog)
        {
            return;
        }

        switch (entry.Severity)
        {
            case RuntimeDiagnosticSeverity.Error:
                this.basePluginLog.Error("[Diagnostics] {Source}: {Message}", entry.Source, entry.Message);
                break;
            case RuntimeDiagnosticSeverity.Warning:
                this.basePluginLog.Warning("[Diagnostics] {Source}: {Message}", entry.Source, entry.Message);
                break;
            default:
                this.basePluginLog.Information("[Diagnostics] {Source}: {Message}", entry.Source, entry.Message);
                break;
        }

        if (!string.IsNullOrWhiteSpace(entry.Details) && entry.Count == 1)
        {
            this.basePluginLog.Information("[Diagnostics] Details for {Source}: {Details}", entry.Source, entry.Details);
        }
    }
}

