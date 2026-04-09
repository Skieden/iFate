using System;

namespace GatherBuddy.Plugin;

internal static class AutoHook
{
	[EzIPC("AutoHook.GetPluginState", false)]
	internal static readonly Func<bool> GetPluginState;

	[EzIPC("AutoHook.GetAutoStartFishing", false)]
	internal static readonly Func<bool> GetAutoStartFishing;

	[EzIPC("AutoHook.SetPluginState", false)]
	internal static readonly Action<bool> SetPluginState;

	[EzIPC("AutoHook.SetAutoStartFishing", false)]
	internal static readonly Action<bool> SetAutoStartFishing;

	[EzIPC("AutoHook.SetAutoGigState", false)]
	internal static readonly Action<bool> SetAutoGigState;

	[EzIPC("AutoHook.CreateAndSelectAnonymousPreset", false)]
	internal static readonly Action<string> CreateAndSelectAnonymousPreset;

	[EzIPC("AutoHook.ImportAndSelectPreset", false)]
	internal static readonly Action<string> ImportAndSelectPreset;

	[EzIPC("AutoHook.SetPreset", false)]
	internal static readonly Action<string> SetPreset;

	[EzIPC("AutoHook.DeleteSelectedPreset", false)]
	internal static readonly Action DeleteSelectedPreset;

	internal static bool Enabled => IPCSubscriber.IsReady("AutoHook");

	static AutoHook()
	{
		EzIPC.Init(typeof(AutoHook), "AutoHook");
	}
}
