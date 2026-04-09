using System;

namespace GatherBuddy.Plugin;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
internal class EzIPCEventAttribute : Attribute
{
	public string? IPCName { get; }

	public bool ApplyPrefix { get; }

	public EzIPCEventAttribute(string? ipcName = null, bool applyPrefix = true)
	{
		IPCName = ipcName;
		ApplyPrefix = applyPrefix;
	}
}
