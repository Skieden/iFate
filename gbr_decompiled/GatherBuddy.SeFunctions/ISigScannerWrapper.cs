namespace GatherBuddy.SeFunctions;

public interface ISigScannerWrapper
{
	nint ModuleBaseAddress { get; }

	nint GetStaticAddressFromSig(string signature, int offset = 0);

	nint ScanText(string signature);
}
