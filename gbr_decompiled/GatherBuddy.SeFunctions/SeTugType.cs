using System;
using GatherBuddy.Enums;

namespace GatherBuddy.SeFunctions;

public sealed class SeTugType : SeAddressBase
{
	public unsafe BiteType Bite
	{
		get
		{
			if (Address == IntPtr.Zero)
			{
				return BiteType.Unknown;
			}
			return *(BiteType*)Address;
		}
	}

	public SeTugType(ISigScannerWrapper sigScanner)
		: base(sigScanner, "48 8D 35 ?? ?? ?? ?? 4C 8B CE")
	{
	}
}
