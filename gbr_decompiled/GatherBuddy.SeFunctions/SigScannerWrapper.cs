using Dalamud.Plugin.Services;

namespace GatherBuddy.SeFunctions;

public class SigScannerWrapper : ISigScannerWrapper
{
	private readonly ISigScanner _sigScanner;

	public nint ModuleBaseAddress => _sigScanner.Module.BaseAddress;

	public SigScannerWrapper(IGameInteropProvider interop)
	{
		_sigScanner = Dalamud.SigScanner;
	}

	public nint GetStaticAddressFromSig(string signature, int offset = 0)
	{
		return _sigScanner.GetStaticAddressFromSig(signature, offset);
	}

	public nint ScanText(string signature)
	{
		return _sigScanner.ScanText(signature);
	}
}
