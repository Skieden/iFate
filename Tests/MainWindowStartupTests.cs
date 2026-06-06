extern alias iFatePlugin;

using System.Collections;
using System.Reflection;
using Dalamud.Data;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Inventory;
using Dalamud.Interface.Textures;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Xunit;

namespace iFate.Tests;

public sealed class MainWindowStartupTests : IDisposable
{
    private readonly string tempDir;

    public MainWindowStartupTests()
    {
        this.tempDir = Path.Combine(Path.GetTempPath(), "iFateStartupTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this.tempDir);
        NullDalamudProxy.ConfigDirectory = new DirectoryInfo(this.tempDir);
    }

    public void Dispose()
    {
        NullDalamudProxy.ConfigDirectory = new DirectoryInfo(Path.GetTempPath());
        try { Directory.Delete(this.tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void MainWindow_CanConstructBindAutomationAndDispose_WithNullDalamudServices()
    {
        var configuration = new iFatePlugin::iFate.Configuration();
        var pluginLog = Create<IPluginLog>();
        using var diagnostics = new global::iFate.Services.RuntimeDiagnostics();
        using var activityJournal = new global::iFate.Services.ActivityJournal(
            this.tempDir,
            new global::iFate.Services.DefaultPluginLogAdapter(pluginLog),
            configuration.ActivityJournalRetentionHours,
            configuration.EncryptActivityJournal,
            configuration.EncryptOnDiskTelemetry);
        var combatLearningStore = new global::iFate.Services.Persistence.CombatLearningStore(this.tempDir);
        var combatTelemetryStore = new global::iFate.Services.Persistence.CombatTelemetryStore(this.tempDir);

        using var window = new iFatePlugin::iFate.Windows.MainWindow(new iFatePlugin::iFate.Windows.MainWindowDependencies(
            configuration,
            combatLearningStore,
            combatTelemetryStore,
            Create<IFateTable>(),
            Create<IClientState>(),
            Create<IPlayerState>(),
            Create<IObjectTable>(),
            Create<IPartyList>(),
            Create<IDataManager>(),
            Create<IAetheryteList>(),
            Create<IChatGui>(),
            Create<IGameGui>(),
            Create<INamePlateGui>(),
            Create<ITargetManager>(),
            Create<IUnlockState>(),
            Create<ICondition>(),
            Create<IGameInventory>(),
            Create<ICommandManager>(),
            Create<IFramework>(),
            Create<IDalamudPluginInterface>(),
            pluginLog,
            Create<ITextureProvider>(),
            diagnostics,
            activityJournal,
            new FakeTeleportController()));

        var services = new iFatePlugin::iFate.Services.ServiceContainer();
        services.Register(configuration);
        services.Register(combatLearningStore);
        services.Register(combatTelemetryStore);
        services.Register(activityJournal);
        services.Register(pluginLog);
        services.Register(Create<IObjectTable>());
        services.Register(Create<IClientState>());
        services.Register(Create<ICondition>());
        services.Register(Create<IPlayerState>());
        services.Register(Create<ITargetManager>());
        services.Register(Create<IDalamudPluginInterface>());
        services.Register(window);
        services.Register(new iFatePlugin::iFate.Services.FateInteractionContext());

        var automationServices = new iFatePlugin::iFate.Windows.MainWindowAutomationServices(
            new iFatePlugin::iFate.Services.FateAutomationService(services),
            new iFatePlugin::iFate.Services.MovementAutomationService(services),
            new iFatePlugin::iFate.Services.RoutePlannerService(services),
            new iFatePlugin::iFate.Services.SightingsService(services),
            new iFatePlugin::iFate.Services.NativeCombatService(services));

        window.BindAutomationServices(automationServices);

        Assert.Same(automationServices.MovementAutomation, window.MovementAutomation);
        Assert.Same(automationServices.RoutePlanner, window.RoutePlanner);
        Assert.Same(automationServices.Sightings, window.Sightings);
        Assert.Same(automationServices.NativeCombat, window.NativeCombat);
        Assert.Same(automationServices.FateAutomation, window.FateAutomation);
    }

    private static T Create<T>() where T : class
        => DispatchProxy.Create<T, NullDalamudProxy>();

    private sealed class FakeTeleportController : global::iFate.Services.ITeleportController
    {
        public bool EnsureMounted()
            => true;

        public bool TeleportTo(uint aetheryteId)
            => false;
    }

    private class NullDalamudProxy : DispatchProxy
    {
        public static DirectoryInfo ConfigDirectory { get; set; } = new(Path.GetTempPath());

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod is null)
            {
                return null;
            }

            if (targetMethod.Name == "get_ConfigDirectory")
            {
                return ConfigDirectory;
            }

            if (targetMethod.ReturnType == typeof(void))
            {
                return null;
            }

            if (targetMethod.ReturnType == typeof(string))
            {
                return string.Empty;
            }

            if (typeof(IEnumerator).IsAssignableFrom(targetMethod.ReturnType))
            {
                return Array.Empty<object>().GetEnumerator();
            }

            if (targetMethod.ReturnType.IsValueType)
            {
                return Activator.CreateInstance(targetMethod.ReturnType);
            }

            return null;
        }
    }
}
