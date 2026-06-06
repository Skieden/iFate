using Dalamud.Data;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui;
using Dalamud.Game.Inventory;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Interface.Textures;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using iFate.Services;
using iFate.Services.Persistence;

namespace iFate.Windows;

internal sealed record MainWindowDependencies(
    Configuration Configuration,
    CombatLearningStore CombatLearningStore,
    CombatTelemetryStore CombatTelemetryStore,
    IFateTable FateTable,
    IClientState ClientState,
    IPlayerState PlayerState,
    IObjectTable ObjectTable,
    IPartyList PartyList,
    IDataManager DataManager,
    IAetheryteList AetheryteList,
    IChatGui ChatGui,
    IGameGui GameGui,
    INamePlateGui NamePlateGui,
    ITargetManager TargetManager,
    IUnlockState UnlockState,
    ICondition Condition,
    IGameInventory GameInventory,
    ICommandManager CommandManager,
    IFramework Framework,
    IDalamudPluginInterface PluginInterface,
    IPluginLog PluginLog,
    ITextureProvider TextureProvider,
    RuntimeDiagnostics Diagnostics,
    ActivityJournal ActivityJournal,
    ITeleportController? TeleportController = null);

internal sealed record MainWindowAutomationServices(
    FateAutomationService FateAutomation,
    MovementAutomationService MovementAutomation,
    RoutePlannerService RoutePlanner,
    SightingsService Sightings,
    NativeCombatService NativeCombat);
