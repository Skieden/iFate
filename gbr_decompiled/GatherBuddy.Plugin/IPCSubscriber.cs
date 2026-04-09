using Dalamud.Plugin;
using GatherBuddy.Utility;

namespace GatherBuddy.Plugin;

internal static class IPCSubscriber
{
	public static bool IsReady(string pluginName)
	{
		IDalamudPlugin instance;
		return ReflectionHelpers.TryGetDalamudPlugin(pluginName, out instance);
	}
}
