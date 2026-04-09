using System;

namespace GatherBuddy.Plugin;

internal static class AllaganTools
{
	[EzIPC("AllaganTools.ItemCountOwned", false)]
	internal static readonly Func<uint, bool, uint[], uint> ItemCountOwned;

	internal static bool Enabled => IPCSubscriber.IsReady("InventoryTools");

	static AllaganTools()
	{
		EzIPC.Init(typeof(AllaganTools), "AllaganTools");
	}
}
