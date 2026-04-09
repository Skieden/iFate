using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Game.Text.SeStringHandling;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using InteropGenerator.Runtime;

namespace GatherBuddy.SeFunctions;

public class MacroManager : IDisposable
{
	public const int DefaultLineSize = 256;

	public const int NumMacroLines = 15;

	public const int NumRequiredLines = 6;

	public unsafe Macro* Macro;

	public unsafe RaptureShellModule* Module => ((UIModule)((Framework)Framework.Instance()).GetUIModule()).GetRaptureShellModule();

	public unsafe MacroManager()
	{
		Macro = (Macro*)Marshal.AllocHGlobal(Unsafe.SizeOf<Macro>());
		PrepareMacro(Macro);
		PrepareDefault();
	}

	public unsafe void Dispose()
	{
		DisposeMacro(Macro);
		Marshal.FreeHGlobal((nint)Macro);
	}

	public unsafe static void ClearString(ref Utf8String ret)
	{
		ret.BufUsed = 1L;
		ret.IsEmpty = true;
		ret.StringLength = 0L;
		*ret.StringPtr.Value = 0;
	}

	public unsafe static void CreateEmptyString(ref Utf8String ret)
	{
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		ret.BufSize = 64L;
		ret.IsUsingInlineBuffer = true;
		fixed (byte* ptr = ((Utf8String)(ref ret)).InlineBuffer)
		{
			ret.StringPtr = CStringPointer.op_Implicit(ptr);
		}
		ClearString(ref ret);
	}

	public unsafe static void CreateTempString(ref Utf8String ret)
	{
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		ret.BufSize = 256L;
		ret.IsUsingInlineBuffer = false;
		ret.StringPtr = CStringPointer.op_Implicit((byte*)Marshal.AllocHGlobal(256));
		ClearString(ref ret);
	}

	public unsafe static void DisposeString(ref Utf8String ret)
	{
		if (ret.BufSize == 256)
		{
			Marshal.FreeHGlobal((nint)ret.StringPtr.Value);
		}
		CreateEmptyString(ref ret);
	}

	private unsafe static bool CopyBytes(byte[] bytes, ref Utf8String ret)
	{
		if (bytes.Length + 1 >= ret.BufSize)
		{
			return false;
		}
		Marshal.Copy(bytes, 0, (nint)ret.StringPtr.Value, bytes.Length);
		ret.BufUsed = bytes.Length + 1;
		ret.StringLength = bytes.Length;
		ret.StringPtr.Value[bytes.Length] = 0;
		return true;
	}

	public static bool CopyString(string text, ref Utf8String ret)
	{
		return CopyBytes(Encoding.UTF8.GetBytes(text), ref ret);
	}

	public static bool CopyString(SeString text, ref Utf8String ret)
	{
		return CopyBytes(text.Encode(), ref ret);
	}

	public unsafe static void PrepareMacro(Macro* macro)
	{
		CreateEmptyString(ref ((Macro)macro).Name);
		for (int i = 0; i < 6; i++)
		{
			CreateTempString(ref ((Macro)macro).Lines[i]);
		}
		for (int j = 6; j < 15; j++)
		{
			CreateEmptyString(ref ((Macro)macro).Lines[j]);
		}
	}

	public unsafe static void DisposeMacro(Macro* macro)
	{
		for (int i = 0; i < 6; i++)
		{
			DisposeString(ref ((Macro)macro).Lines[i]);
		}
	}

	public unsafe bool ExecuteMacroLines(IList<SeString> lines)
	{
		for (int i = 0; i < lines.Count; i++)
		{
			if (!CopyString(lines[i], ref ((Macro)Macro).Lines[i]))
			{
				return false;
			}
		}
		for (int j = lines.Count; j < 6; j++)
		{
			ClearString(ref ((Macro)Macro).Lines[j]);
		}
		((RaptureShellModule)Module).ExecuteMacro(Macro);
		return true;
	}

	public bool ExecuteMacroLines(params SeString[] lines)
	{
		return ExecuteMacroLines((IList<SeString>)lines);
	}

	public unsafe void PrepareDefault()
	{
		CopyString("/gatherbuddy identify", ref ((Macro)Macro).Lines[0]);
		CopyString("/gatherbuddy mapmarker", ref ((Macro)Macro).Lines[1]);
		CopyString("/gatherbuddy teleport", ref ((Macro)Macro).Lines[2]);
		CopyString("/gatherbuddy information", ref ((Macro)Macro).Lines[3]);
		CopyString("/gatherbuddy gearchange", ref ((Macro)Macro).Lines[4]);
		CopyString("/gatherbuddy waymarks", ref ((Macro)Macro).Lines[5]);
	}

	public unsafe void Execute()
	{
		((RaptureShellModule)Module).ExecuteMacro(Macro);
	}
}
