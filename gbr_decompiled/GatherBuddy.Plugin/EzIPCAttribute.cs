using System;

namespace GatherBuddy.Plugin;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field)]
internal class EzIPCAttribute : Attribute
{
	public string? IPCName { get; }

	public bool ApplyPrefix { get; }

	public EzIPCAttribute(string? ipcName = null, bool applyPrefix = true)
	{
		IPCName = ipcName;
		ApplyPrefix = applyPrefix;
	}
}
