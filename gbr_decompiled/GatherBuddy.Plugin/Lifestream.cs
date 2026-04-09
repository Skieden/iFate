using System;

namespace GatherBuddy.Plugin;

internal static class Lifestream
{
	[EzIPC("Lifestream.ExecuteCommand", false)]
	internal static readonly Action<string> ExecuteCommand;

	[EzIPC("Lifestream.IsBusy", false)]
	internal static readonly Func<bool> IsBusy;

	[EzIPC("Lifestream.Abort", false)]
	internal static readonly Action Abort;

	[EzIPC("Lifestream.AethernetTeleport", false)]
	internal static readonly Func<string, bool> AethernetTeleport;

	[EzIPC("Lifestream.ChangeCharacter", false)]
	internal static readonly Func<string, string, int> ChangeCharacter;

	internal static bool Enabled => IPCSubscriber.IsReady("Lifestream");

	static Lifestream()
	{
		EzIPC.Init(typeof(Lifestream), "Lifestream");
	}
}
