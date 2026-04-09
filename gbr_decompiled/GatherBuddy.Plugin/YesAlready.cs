using System.Collections.Generic;

namespace GatherBuddy.Plugin;

internal static class YesAlready
{
	private static bool _locked;

	internal static void Lock()
	{
		HashSet<string> hashSet = default(HashSet<string>);
		if (!_locked && Dalamud.PluginInterface.TryGetData<HashSet<string>>("YesAlready.StopRequests", ref hashSet))
		{
			hashSet.Add(Dalamud.PluginInterface.InternalName);
			_locked = true;
		}
	}

	internal static void Unlock()
	{
		HashSet<string> hashSet = default(HashSet<string>);
		if (_locked && Dalamud.PluginInterface.TryGetData<HashSet<string>>("YesAlready.StopRequests", ref hashSet))
		{
			hashSet.Remove(Dalamud.PluginInterface.InternalName);
			_locked = false;
		}
	}
}
