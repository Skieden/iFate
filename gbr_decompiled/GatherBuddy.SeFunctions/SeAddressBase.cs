using System;
using ElliLib.Log;

namespace GatherBuddy.SeFunctions;

public class SeAddressBase
{
	public readonly nint Address;

	public SeAddressBase(ISigScannerWrapper sigScanner, string signature, int offset = 0)
	{
		Address = sigScanner.GetStaticAddressFromSig(signature, offset);
		if (Address != IntPtr.Zero && offset == 0)
		{
			Address += offset;
		}
		ulong t = (ulong)(((IntPtr)Address).ToInt64() - ((IntPtr)sigScanner.ModuleBaseAddress).ToInt64());
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(27, 3, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendFormatted(GetType().Name);
			builder.AppendLiteral(" address 0x");
			builder.AppendFormatted(((IntPtr)Address).ToInt64(), "X16");
			builder.AppendLiteral(", baseOffset 0x");
			builder.AppendFormatted(t, "X16");
			builder.AppendLiteral(".");
		}
		log.Debug(builder);
	}
}
