using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Text.SeStringHandling;
using FFXIVClientStructs.FFXIV.Component.GUI;
using InteropGenerator.Runtime;

namespace GatherBuddy.Automation;

public class AtkReader
{
	protected unsafe readonly AtkUnitBase* addon;

	protected readonly int beginOffset;

	public unsafe bool IsNull
	{
		get
		{
			if (addon != null)
			{
				return ((AtkUnitBase)addon).AtkValuesCount == 0;
			}
			return true;
		}
	}

	public unsafe AtkReader(nint ptr, int beginOffset = 0)
	{
		addon = (AtkUnitBase*)ptr;
		this.beginOffset = beginOffset;
	}

	public unsafe AtkReader(AtkUnitBase* addon, int beginOffset = 0)
	{
		this.addon = addon;
		this.beginOffset = beginOffset;
	}

	protected unsafe uint? ReadUInt(int index)
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Invalid comparison between Unknown and I4
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Invalid comparison between Unknown and I4
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		int num = beginOffset + index;
		if (addon == null || num < 0 || num >= ((AtkUnitBase)addon).AtkValuesCount)
		{
			return null;
		}
		AtkValue val = ((AtkValue*)((AtkUnitBase)addon).AtkValues)[num];
		ValueType type = val.Type;
		if ((int)type != 3)
		{
			if ((int)type == 5)
			{
				return val.UInt;
			}
			return null;
		}
		return (uint)val.Int;
	}

	protected unsafe bool? ReadBool(int index)
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Expected I4, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		int num = beginOffset + index;
		if (addon == null || num < 0 || num >= ((AtkUnitBase)addon).AtkValuesCount)
		{
			return null;
		}
		AtkValue val = ((AtkValue*)((AtkUnitBase)addon).AtkValues)[num];
		ValueType type = val.Type;
		return (type - 2) switch
		{
			0 => val.Bool, 
			1 => val.Int != 0, 
			3 => val.UInt != 0, 
			_ => null, 
		};
	}

	protected unsafe SeString ReadSeString(int index)
	{
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Invalid comparison between Unknown and I4
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		int num = beginOffset + index;
		if (addon == null || num < 0 || num >= ((AtkUnitBase)addon).AtkValuesCount)
		{
			return SeString.Empty;
		}
		AtkValue val = ((AtkValue*)((AtkUnitBase)addon).AtkValues)[num];
		if ((int)val.Type == 8 && CStringPointer.op_Implicit(val.String) != null)
		{
			return SeString.Parse(CStringPointer.op_Implicit(val.String));
		}
		return SeString.Empty;
	}

	protected unsafe IEnumerable<T> Loop<T>(int startOffset, int stride, int count) where T : class
	{
		return Enumerable.Range(0, count).Select(delegate(int i)
		{
			int num = startOffset + i * stride;
			return (Activator.CreateInstance(typeof(T), (nint)addon, num) as T) ?? throw new NotImplementedException();
		});
	}
}
