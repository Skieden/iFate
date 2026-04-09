using System;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Game.Event;

namespace GatherBuddy.SeFunctions;

public sealed class EventFramework
{
	[StructLayout(LayoutKind.Explicit)]
	internal struct FishingManagerStruct
	{
		[FieldOffset(456)]
		public FishingState FishingState;

		[FieldOffset(476)]
		public byte CurrentSelectedSwimBait;

		[FieldOffset(480)]
		public uint SwimBaitId1;

		[FieldOffset(484)]
		public uint SwimBaitId2;

		[FieldOffset(488)]
		public uint SwimBaitId3;
	}

	private const int FishingManagerOffset = 112;

	public unsafe nint Address => (nint)EventFramework.Instance();

	internal unsafe FishingManagerStruct* FishingManager
	{
		get
		{
			if (Address == IntPtr.Zero)
			{
				return null;
			}
			nint num = Address + 112;
			if (num == IntPtr.Zero)
			{
				return null;
			}
			return *(FishingManagerStruct**)num;
		}
	}

	public unsafe uint? CurrentSwimBait
	{
		get
		{
			FishingManagerStruct* fishingManager = FishingManager;
			if (fishingManager == null)
			{
				return null;
			}
			switch (fishingManager->CurrentSelectedSwimBait)
			{
			case 0:
				if (fishingManager->SwimBaitId1 != 0)
				{
					return fishingManager->SwimBaitId1;
				}
				break;
			case 1:
				if (fishingManager->SwimBaitId2 != 0)
				{
					return fishingManager->SwimBaitId2;
				}
				break;
			case 2:
				if (fishingManager->SwimBaitId3 != 0)
				{
					return fishingManager->SwimBaitId3;
				}
				break;
			}
			return null;
		}
	}

	public unsafe int NumSwimBait
	{
		get
		{
			FishingManagerStruct* fishingManager = FishingManager;
			if (fishingManager == null)
			{
				return 0;
			}
			return ((fishingManager->SwimBaitId1 != 0) ? 1 : 0) + ((fishingManager->SwimBaitId2 != 0) ? 1 : 0) + ((fishingManager->SwimBaitId3 != 0) ? 1 : 0);
		}
	}

	public unsafe FishingState FishingState
	{
		get
		{
			FishingManagerStruct* fishingManager = FishingManager;
			if (fishingManager == null)
			{
				return FishingState.None;
			}
			return fishingManager->FishingState;
		}
	}

	public unsafe uint? SwimBait(int idx)
	{
		FishingManagerStruct* fishingManager = FishingManager;
		if (fishingManager == null)
		{
			return null;
		}
		switch (idx)
		{
		case 0:
			if (fishingManager->SwimBaitId1 != 0)
			{
				return fishingManager->SwimBaitId1;
			}
			break;
		case 1:
			if (fishingManager->SwimBaitId2 != 0)
			{
				return fishingManager->SwimBaitId2;
			}
			break;
		case 2:
			if (fishingManager->SwimBaitId3 != 0)
			{
				return fishingManager->SwimBaitId3;
			}
			break;
		}
		return null;
	}
}
