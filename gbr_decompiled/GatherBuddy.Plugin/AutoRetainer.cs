using System;
using System.Collections.Generic;

namespace GatherBuddy.Plugin;

internal static class AutoRetainer
{
	public class OfflineRetainerData
	{
		public string Name { get; set; } = string.Empty;

		public uint VentureEndsAt { get; set; }

		public bool HasVenture { get; set; }
	}

	public class OfflineCharacterData
	{
		public ulong CID { get; set; }

		public string Name { get; set; } = string.Empty;

		public string World { get; set; } = string.Empty;

		public bool Enabled { get; set; }

		public List<OfflineRetainerData> RetainerData { get; set; } = new List<OfflineRetainerData>();
	}

	private static EzIPCDisposalToken[] _disposalTokens;

	[EzIPC(null, true)]
	internal static readonly Func<bool> IsBusy;

	[EzIPC(null, true)]
	internal static readonly Func<Dictionary<ulong, HashSet<string>>> GetEnabledRetainers;

	[EzIPC(null, true)]
	internal static readonly Action AbortAllTasks;

	[EzIPC(null, true)]
	internal static readonly Action DisableAllFunctions;

	[EzIPC(null, true)]
	internal static readonly Action EnableMultiMode;

	[EzIPC("AutoRetainer.GetOfflineCharacterData", false)]
	internal static readonly Func<ulong, OfflineCharacterData> GetOfflineCharacterData;

	internal static bool IsEnabled => IPCSubscriber.IsReady("AutoRetainer");

	static AutoRetainer()
	{
		_disposalTokens = EzIPC.Init(typeof(AutoRetainer), "AutoRetainer.PluginState", SafeWrapper.IPCException);
	}
}
