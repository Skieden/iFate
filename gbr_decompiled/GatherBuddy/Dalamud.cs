using System;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace GatherBuddy;

public class Dalamud
{
	[PluginService]
	public static IDalamudPluginInterface PluginInterface { get; private set; }

	[PluginService]
	public static ICommandManager Commands { get; private set; }

	[PluginService]
	public static IDataManager GameData { get; private set; }

	[PluginService]
	public static IClientState ClientState { get; private set; }

	[PluginService]
	public static IObjectTable Objects { get; private set; }

	[PluginService]
	public static IPlayerState PlayerState { get; private set; }

	[PluginService]
	public static IChatGui Chat { get; private set; }

	[PluginService]
	public static IFramework Framework { get; private set; }

	[PluginService]
	public static ICondition Conditions { get; private set; }

	[PluginService]
	public static IKeyState Keys { get; private set; }

	[PluginService]
	public static IGameGui GameGui { get; private set; }

	[PluginService]
	public static ITargetManager Targets { get; private set; }

	[PluginService]
	public static IGameInteropProvider Interop { get; private set; }

	[PluginService]
	public static ITextureProvider Textures { get; private set; }

	[PluginService]
	public static IContextMenu ContextMenu { get; private set; }

	[PluginService]
	public static INotificationManager Notifications { get; private set; }

	[PluginService]
	public static IPluginLog Log { get; private set; }

	[PluginService]
	public static IAddonLifecycle AddonLifecycle { get; private set; }

	[PluginService]
	public static IGamepadState GamepadState { get; private set; }

	[PluginService]
	public static IGameConfig GameConfig { get; private set; }

	[PluginService]
	public static IGameInteropProvider Hooking { get; private set; }

	[PluginService]
	public static IGameInventory GameInventory { get; private set; }

	[PluginService]
	public static ISigScanner SigScanner { get; private set; }

	[PluginService]
	public static IToastGui ToastGui { get; private set; }

	public static void Initialize(IDalamudPluginInterface pluginInterface)
	{
		pluginInterface.Create<Dalamud>(Array.Empty<object>());
	}
}
