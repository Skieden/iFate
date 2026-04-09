using System;
using System.Runtime.InteropServices;
using System.Text;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.System.Memory;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace GatherBuddy.Automation;

public static class Chat
{
	private unsafe delegate void SanitizeStringDelegate(Utf8String* stringPtr, int a2, nint a3);

	[Obsolete("Use Chat.ExecuteCommand directly")]
	public static class Instance
	{
		public static void ExecuteCommand(string message)
		{
			Chat.ExecuteCommand(message);
		}
	}

	private const string SanitizeStringSignature = "48 89 5C 24 ?? 55 56 57 41 54 41 55 41 56 41 57 48 8D 6C 24 ?? 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 45 70 4D 8B F8 4C 89 44 24 ?? 4C 8B 05 ?? ?? ?? ?? 44 8B E2";

	private static SanitizeStringDelegate? _sanitizeString;

	private static void InitializeSanitizeString()
	{
		if (_sanitizeString == null)
		{
			nint num = Dalamud.SigScanner.ScanText("48 89 5C 24 ?? 55 56 57 41 54 41 55 41 56 41 57 48 8D 6C 24 ?? 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 45 70 4D 8B F8 4C 89 44 24 ?? 4C 8B 05 ?? ?? ?? ?? 44 8B E2");
			_sanitizeString = Marshal.GetDelegateForFunctionPointer<SanitizeStringDelegate>(num);
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(39, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[Chat] SanitizeString initialized at 0x");
				builder.AppendFormatted<nint>(num, "X16");
			}
			log.Debug(builder);
		}
	}

	private unsafe static string SanitizeText(string text)
	{
		InitializeSanitizeString();
		Utf8String* ptr = Utf8String.FromString(text);
		_sanitizeString(ptr, 639, IntPtr.Zero);
		string? result = ((object)(*(Utf8String*)ptr)/*cast due to .constrained prefix*/).ToString();
		((Utf8String)ptr).Dtor();
		IMemorySpace.Free<Utf8String>(ptr);
		return result;
	}

	private unsafe static void SendMessageUnsafe(byte[] message)
	{
		UIModule* intPtr = UIModule.Instance();
		Utf8String* ptr = Utf8String.FromString(new string(Encoding.UTF8.GetChars(message)));
		((UIModule)intPtr).ProcessChatBoxEntry(ptr, (IntPtr)0, false);
		((Utf8String)ptr).Dtor();
		IMemorySpace.Free<Utf8String>(ptr);
		GatherBuddy.Log.Debug("[Chat] Message sent");
	}

	public static void SendMessage(string message)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(message);
		if (bytes.Length == 0)
		{
			GatherBuddy.Log.Error("[Chat] Attempted to send empty message");
			throw new ArgumentException("message is empty", "message");
		}
		if (bytes.Length > 500)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(56, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[Chat] Attempted to send message longer than 500 bytes: ");
				builder.AppendFormatted(bytes.Length);
			}
			log.Error(builder);
			throw new ArgumentException("message is longer than 500 bytes", "message");
		}
		if (message.Length != SanitizeText(message).Length)
		{
			GatherBuddy.Log.Error("[Chat] Message contained invalid characters");
			throw new ArgumentException("message contained invalid characters", "message");
		}
		if (message.Contains('\n'))
		{
			GatherBuddy.Log.Error("[Chat] Message cannot contain newlines");
			throw new ArgumentException("message can't contain multiple lines", "message");
		}
		if (message.Contains('\r'))
		{
			GatherBuddy.Log.Error("[Chat] Message cannot contain carriage return");
			throw new ArgumentException("message can't contain carriage return", "message");
		}
		SendMessageUnsafe(bytes);
	}

	public static void ExecuteCommand(string message)
	{
		if (!message.StartsWith("/"))
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(58, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[Chat] Attempted to execute command without slash prefix: ");
				builder.AppendFormatted(message);
			}
			log.Error(builder);
			throw new InvalidOperationException("Attempted to execute command but was not prefixed with a slash: " + message);
		}
		SendMessage(message);
	}
}
