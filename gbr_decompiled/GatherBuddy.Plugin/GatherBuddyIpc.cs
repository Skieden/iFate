using System;

namespace GatherBuddy.Plugin;

public sealed class GatherBuddyIpc : IDisposable
{
	public const int IpcVersion = 2;

	private readonly GatherBuddy _plugin;

	[EzIPCEvent(null, true)]
	public Action AutoGatherWaiting;

	[EzIPCEvent(null, true)]
	public Action<bool> AutoGatherEnabledChanged;

	public GatherBuddyIpc(GatherBuddy plugin)
	{
		_plugin = plugin;
		EzIPC.Init(this, "GatherBuddyReborn");
	}

	[EzIPC(null, true)]
	public int Version()
	{
		return 2;
	}

	[EzIPC(null, true)]
	public uint Identify(string text)
	{
		return _plugin.Executor.Identificator.IdentifyGatherable(text)?.ItemId ?? _plugin.Executor.Identificator.IdentifyFish(text)?.ItemId ?? 0;
	}

	[EzIPC(null, true)]
	public bool IsAutoGatherEnabled()
	{
		return GatherBuddy.AutoGather.Enabled;
	}

	[EzIPC(null, true)]
	public string GetAutoGatherStatusText()
	{
		return GatherBuddy.AutoGather.AutoStatus;
	}

	[EzIPC(null, true)]
	public void SetAutoGatherEnabled(bool enabled)
	{
		GatherBuddy.AutoGather.Enabled = enabled;
	}

	[EzIPC(null, true)]
	public bool IsAutoGatherWaiting()
	{
		return GatherBuddy.AutoGather.Waiting;
	}

	public void Dispose()
	{
	}
}
