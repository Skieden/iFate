using System;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Game.NativeWrapper;
using Dalamud.Plugin.Services;
using ElliLib.Log;

namespace GatherBuddy.SeFunctions;

public class CommandManager
{
	private readonly ProcessChatBox _processChatBox;

	private readonly nint _uiModulePtr;

	public CommandManager(IGameGui gameGui, ProcessChatBox processChatBox)
	{
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		_processChatBox = processChatBox;
		_uiModulePtr = UIModulePtr.op_Implicit(gameGui.GetUIModule());
	}

	public CommandManager(IGameGui gameGui, ISigScanner sigScanner)
		: this(gameGui, new ProcessChatBox(sigScanner))
	{
	}

	public bool Execute(string message)
	{
		if (Dalamud.Commands.ProcessCommand(message))
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(28, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Executed Dalamud command \"");
				builder.AppendFormatted(message);
				builder.AppendLiteral("\".");
			}
			log.Verbose(builder);
			return true;
		}
		if (_uiModulePtr == IntPtr.Zero)
		{
			GatherBuddy.Log.Error("Can not execute \"{message}\" because no uiModulePtr is available.");
			return false;
		}
		(nint, long) tuple = PrepareString(message);
		nint item = tuple.Item1;
		long item2 = tuple.Item2;
		nint num = PrepareContainer(item, item2);
		_processChatBox.Invoke(_uiModulePtr, num, IntPtr.Zero, (byte)0);
		Marshal.FreeHGlobal(num);
		Marshal.FreeHGlobal(item);
		return false;
	}

	private static (nint, long) PrepareString(string message)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(message);
		nint num = Marshal.AllocHGlobal(bytes.Length + 30);
		Marshal.Copy(bytes, 0, num, bytes.Length);
		Marshal.WriteByte(num + bytes.Length, 0);
		return (num, bytes.Length + 1);
	}

	private static nint PrepareContainer(nint message, long length)
	{
		nint num = Marshal.AllocHGlobal(400);
		Marshal.WriteInt64(num, ((IntPtr)message).ToInt64());
		Marshal.WriteInt64(num + 8, 64L);
		Marshal.WriteInt64(num + 16, length);
		Marshal.WriteInt64(num + 24, 0L);
		return num;
	}
}
