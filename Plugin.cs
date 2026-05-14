using Dalamud.Data;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui;
using Dalamud.Game.Inventory;
using Dalamud.Game.Gui.NamePlate;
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

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commandManager;
    private readonly WindowSystem windowSystem = new("iFate");
    private readonly IPluginLog basePluginLog;
    private readonly RuntimeDiagnostics diagnostics;
    private readonly ActivityJournal activityJournal;
    private readonly CombatLearningStore combatLearningStore;
    private readonly CombatTelemetryStore combatTelemetryStore;
    private readonly MainWindow mainWindow;
    private readonly PresenceTelemetryService? presenceTelemetry;
    private readonly SightingsTelemetryService? sightingsTelemetry;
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
        ITextureProvider textureProvider)
    {
        this.pluginInterface = pluginInterface;
        this.commandManager = commandManager;
        this.basePluginLog = pluginLog;
        this.Configuration = this.pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.Configuration.Initialize(this.pluginInterface);
        this.combatTelemetryStore = new CombatTelemetryStore(this.pluginInterface.ConfigDirectory.FullName);
        this.combatTelemetryStore.MigrateFromLegacy();
        this.combatLearningStore = new CombatLearningStore(this.pluginInterface.ConfigDirectory.FullName);
        this.combatLearningStore.Migrate(this.Configuration.LearningDatabase, onMigrated: () => { this.Configuration.LearningDatabase.Clear(); this.Configuration.Save(); });
        this.diagnostics = new RuntimeDiagnostics();
        this.activityJournal = new ActivityJournal(
            this.pluginInterface.ConfigDirectory.FullName,
            new DefaultPluginLogAdapter(pluginLog),
            this.Configuration.ActivityJournalRetentionHours,
            encryptActivityJournal: this.Configuration.EncryptActivityJournal,
            encryptOnDiskTelemetry: this.Configuration.EncryptOnDiskTelemetry);
        if (this.Configuration.EncryptOnDiskTelemetry || this.Configuration.EncryptActivityJournal)
        {
            try { this.activityJournal.MigrateToEncrypted(this.Configuration.EncryptActivityJournal, this.Configuration.EncryptOnDiskTelemetry); } catch { }
        }
        if (this.Configuration.EncryptOnDiskTelemetry || this.Configuration.EncryptCombatTelemetry)
        {
            try { this.combatTelemetryStore.MigrateToEncrypted(encryptCombatTelemetry: this.Configuration.EncryptCombatTelemetry, encryptOnDiskTelemetry: this.Configuration.EncryptOnDiskTelemetry); } catch { }
        }
        var reportingPluginLog = new ReportingPluginLog(pluginLog, this.diagnostics, this.activityJournal, "iFate");

        this.mainWindow = new MainWindow(
            this.Configuration,
            this.combatLearningStore,
            this.combatTelemetryStore,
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
            this.activityJournal);
        // Only create the presence telemetry service when the user has opted in
        // or an endpoint is explicitly configured. This avoids spawning background
        // workers when telemetry is disabled by default.
        if (this.Configuration.EnablePresenceTelemetry || !string.IsNullOrWhiteSpace(this.Configuration.PresenceTelemetryEndpoint))
        {
            this.presenceTelemetry = new PresenceTelemetryService(
                this.Configuration,
                reportingPluginLog,
                this.activityJournal,
                this.mainWindow.GetPresenceTelemetrySnapshot);
            this.mainWindow.BindPresenceTelemetryService(this.presenceTelemetry);
        }
        if (this.Configuration.EnableSightingsTelemetry || !string.IsNullOrWhiteSpace(this.Configuration.SightingsTelemetryEndpoint))
        {
            this.sightingsTelemetry = new SightingsTelemetryService(this.Configuration, reportingPluginLog, this.activityJournal);
            this.mainWindow.BindSightingsTelemetryService(this.sightingsTelemetry);
        }
        this.selfAuditService = new SelfAuditService(this.pluginInterface, this.diagnostics, this.activityJournal, this.Configuration, reportingPluginLog);
        this.mainWindow.BindSelfAuditService(this.selfAuditService);
        if (this.Configuration.EnablePeriodicSelfAudit)
        {
            this.selfAuditService.StartPeriodicAudit(TimeSpan.FromMinutes(Math.Max(1, this.Configuration.SelfAuditIntervalMinutes)));
        }
        this.windowSystem.AddWindow(this.mainWindow);

        this.commandManager.AddHandler(CommandName, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open the iFate tracker window.",
            ShowInHelp = true,
        });

        this.pluginInterface.UiBuilder.Draw += this.DrawUi;
        this.pluginInterface.UiBuilder.OpenConfigUi += this.OpenConfigUi;
        this.pluginInterface.UiBuilder.OpenMainUi += this.OpenMainUi;
        this.diagnostics.DiagnosticReported += this.OnDiagnosticReported;
        AppDomain.CurrentDomain.UnhandledException += this.OnUnhandledException;
        TaskScheduler.UnobservedTaskException += this.OnUnobservedTaskException;

        this.activityJournal.Record(ActivityJournalOrigin.System, "Lifecycle", "Plugin loaded", $"Command {CommandName} ready.");
        reportingPluginLog.Information("iFate loaded.");
    }

    public string Name => "iFate";

    public Configuration Configuration { get; }

    public void Dispose()
    {
        this.diagnostics.DiagnosticReported -= this.OnDiagnosticReported;
        AppDomain.CurrentDomain.UnhandledException -= this.OnUnhandledException;
        TaskScheduler.UnobservedTaskException -= this.OnUnobservedTaskException;
        this.pluginInterface.UiBuilder.Draw -= this.DrawUi;
        this.pluginInterface.UiBuilder.OpenConfigUi -= this.OpenConfigUi;
        this.pluginInterface.UiBuilder.OpenMainUi -= this.OpenMainUi;
        this.commandManager.RemoveHandler(CommandName);
        this.windowSystem.RemoveAllWindows();
        this.presenceTelemetry?.Dispose();
        this.sightingsTelemetry?.Dispose();
        if (this.selfAuditService != null)
        {
            this.selfAuditService.Dispose();
        }
        this.mainWindow.Dispose();
        this.diagnostics.Dispose();
        this.activityJournal.Record(ActivityJournalOrigin.System, "Lifecycle", "Plugin unloaded");
        this.activityJournal.Dispose();
    }

    public System.Threading.Tasks.ValueTask DisposeAsync()
    {
        this.Dispose();
        return new System.Threading.Tasks.ValueTask();
    }

    private void OnCommand(string command, string arguments)
    {
        var arg = (arguments ?? string.Empty).Trim();
        // Support a debug command to emit a stop telemetry snapshot for testing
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

        this.activityJournal.Record(ActivityJournalOrigin.Manual, "UI", "Opened main window from command", string.IsNullOrWhiteSpace(arguments) ? null : arguments.Trim());
        this.mainWindow.IsOpen = true;
    }

    private void DrawUi()
    {
        try
        {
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
        if (args.ExceptionObject is Exception exception)
        {
            this.diagnostics.ReportError("Runtime", "Unhandled plugin exception.", exception, mirrorToExternalLog: true);
            return;
        }

        this.diagnostics.ReportError("Runtime", $"Unhandled plugin exception object: {args.ExceptionObject}", mirrorToExternalLog: true);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs args)
    {
        this.diagnostics.ReportError("Tasks", "Unobserved task exception.", args.Exception, mirrorToExternalLog: true);
        args.SetObserved();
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





