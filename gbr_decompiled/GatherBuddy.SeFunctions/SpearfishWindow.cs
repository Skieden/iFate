using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.Enums;

namespace GatherBuddy.SeFunctions;

[StructLayout(LayoutKind.Explicit)]
public struct SpearfishWindow
{
	[StructLayout(LayoutKind.Explicit)]
	public struct Info
	{
		[FieldOffset(0)]
		public bool Available;

		[FieldOffset(8)]
		public bool InverseDirection;

		[FieldOffset(9)]
		public bool GuaranteedLarge;

		[FieldOffset(10)]
		public SpearfishSize Size;

		[FieldOffset(12)]
		public SpearfishSpeed Speed;
	}

	[FieldOffset(0)]
	public AtkUnitBase Base;

	[FieldOffset(668)]
	public Info Fish1;

	[FieldOffset(696)]
	public Info Fish2;

	[FieldOffset(724)]
	public Info Fish3;

	public unsafe AtkResNode* FishLines => Base.UldManager.NodeList[3];

	public unsafe AtkResNode* Fish1Node => Base.UldManager.NodeList[15];

	public unsafe AtkResNode* Fish2Node => Base.UldManager.NodeList[16];

	public unsafe AtkResNode* Fish3Node => Base.UldManager.NodeList[17];
}
