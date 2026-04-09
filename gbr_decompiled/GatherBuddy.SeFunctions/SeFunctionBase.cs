using System;
using System.Runtime.InteropServices;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using ElliLib.Log;

namespace GatherBuddy.SeFunctions;

public class SeFunctionBase<T> where T : Delegate
{
	public nint Address;

	protected T? FuncDelegate;

	public SeFunctionBase(ISigScanner sigScanner, int offset)
	{
		Address = sigScanner.Module.BaseAddress + offset;
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(27, 3, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendFormatted(GetType().Name);
			builder.AppendLiteral(" address 0x");
			builder.AppendFormatted(((IntPtr)Address).ToInt64(), "X16");
			builder.AppendLiteral(", baseOffset 0x");
			builder.AppendFormatted(offset, "X16");
			builder.AppendLiteral(".");
		}
		log.Debug(builder);
	}

	public SeFunctionBase(ISigScanner sigScanner, string signature, int offset = 0)
	{
		nint num = default(nint);
		if (sigScanner.TryScanText(signature, ref num))
		{
			Address = num + offset;
		}
		else
		{
			Address = IntPtr.Zero;
		}
		ulong t = (ulong)((Address != IntPtr.Zero) ? (((IntPtr)Address).ToInt64() - ((IntPtr)sigScanner.Module.BaseAddress).ToInt64()) : 0);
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

	public T? Delegate()
	{
		if (FuncDelegate != null)
		{
			return FuncDelegate;
		}
		if (Address != IntPtr.Zero)
		{
			FuncDelegate = Marshal.GetDelegateForFunctionPointer<T>(Address);
			return FuncDelegate;
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(59, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Trying to generate delegate for ");
			builder.AppendFormatted(GetType().Name);
			builder.AppendLiteral(", but no pointer available.");
		}
		log.Error(builder);
		return null;
	}

	public dynamic? Invoke(params dynamic[] parameters)
	{
		if (FuncDelegate != null)
		{
			return FuncDelegate.DynamicInvoke(parameters);
		}
		if (Address != IntPtr.Zero)
		{
			FuncDelegate = Marshal.GetDelegateForFunctionPointer<T>(Address);
			return FuncDelegate.DynamicInvoke(parameters);
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(42, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Trying to call ");
			builder.AppendFormatted(GetType().Name);
			builder.AppendLiteral(", but no pointer available.");
		}
		log.Error(builder);
		return null;
	}

	public Hook<T>? CreateHook(IGameInteropProvider provider, T detour)
	{
		bool isEnabled;
		Logger log;
		if (Address != IntPtr.Zero)
		{
			Hook<T> obj = provider.HookFromAddress<T>((IntPtr)Address, detour, (HookBackend)0);
			obj.Enable();
			log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(27, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Hooked onto ");
				builder.AppendFormatted(GetType().Name);
				builder.AppendLiteral(" at address 0x");
				builder.AppendFormatted(((IntPtr)Address).ToInt64(), "X16");
				builder.AppendLiteral(".");
			}
			logger.Debug(builder);
			return obj;
		}
		log = GatherBuddy.Log;
		Logger logger2 = log;
		Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(53, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder2.AppendLiteral("Trying to create Hook for ");
			builder2.AppendFormatted(GetType().Name);
			builder2.AppendLiteral(", but no pointer available.");
		}
		logger2.Error(builder2);
		return null;
	}
}
