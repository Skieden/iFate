using System;
using Dalamud.Game.NativeWrapper;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace GatherBuddy.Automation;

public static class GenericHelpers
{
	public unsafe static bool TryGetAddonByName<T>(string addonName, out T* addon) where T : unmanaged
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		AtkUnitBasePtr addonByName = Dalamud.GameGui.GetAddonByName(addonName, 1);
		addon = (T*)AtkUnitBasePtr.op_Implicit(addonByName);
		if (addon == null)
		{
			return false;
		}
		AtkUnitBase* ptr = (AtkUnitBase*)addon;
		if (((AtkUnitBase)ptr).IsFullyLoaded())
		{
			return ((AtkUnitBase)ptr).IsReady;
		}
		return false;
	}

	public unsafe static bool TryGetAddonByName(string addonName, out AtkUnitBase* addon)
	{
		return GenericHelpers.TryGetAddonByName<AtkUnitBase>(addonName, out addon);
	}

	public unsafe static bool IsAddonReady(AtkUnitBase* addon)
	{
		if (addon == null)
		{
			return false;
		}
		if (((AtkUnitBase)addon).IsFullyLoaded())
		{
			return ((AtkUnitBase)addon).IsReady;
		}
		return false;
	}

	public static bool IsScreenReady()
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		return AtkUnitBasePtr.op_Implicit(Dalamud.GameGui.GetAddonByName("_ScreenInfo", 1)) != (IntPtr)IntPtr.Zero;
	}
}
