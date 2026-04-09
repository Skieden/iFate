using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.SubKinds;
using ElliLib.Classes;
using ElliLib.Log;
using GatherBuddy.AutoGather.Helpers;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Plugin;

public static class Functions
{
	public static bool Swap<T>(IList<T> list, int idx1, int idx2)
	{
		idx1 = Math.Clamp(idx1, 0, list.Count);
		idx2 = Math.Clamp(idx2, 0, list.Count);
		if (idx1 == idx2)
		{
			return false;
		}
		int index = idx1;
		int index2 = idx2;
		T value = list[idx2];
		T value2 = list[idx1];
		list[index] = value;
		list[index2] = value2;
		return true;
	}

	public static FileInfo? ObtainSaveFile(string fileName)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(Dalamud.PluginInterface.GetPluginConfigDirectory());
		if (directoryInfo.Exists)
		{
			return new FileInfo(Path.Combine(directoryInfo.FullName, fileName));
		}
		try
		{
			directoryInfo.Create();
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(37, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not create save directory at ");
				builder.AppendFormatted(directoryInfo.FullName);
				builder.AppendLiteral(":\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
			return null;
		}
		return new FileInfo(Path.Combine(directoryInfo.FullName, fileName));
	}

	public static bool CompareCi(string lhs, string rhs)
	{
		return string.Compare(lhs, rhs, StringComparison.InvariantCultureIgnoreCase) == 0;
	}

	public static bool TryParseBoolean(string text, out bool parsed)
	{
		parsed = false;
		if (text.Length == 1)
		{
			if (text[0] != '1')
			{
				return text[0] == '0';
			}
			parsed = true;
			return true;
		}
		if (!CompareCi(text, "on") && !CompareCi(text, "true"))
		{
			if (!CompareCi(text, "off"))
			{
				return CompareCi(text, "false");
			}
			return true;
		}
		parsed = true;
		return true;
	}

	[DllImport("msvcrt.dll")]
	private unsafe static extern int memcmp(byte* b1, byte* b2, int count);

	public unsafe static bool MemCmpUnchecked(byte* ptr1, byte* ptr2, int count)
	{
		return memcmp(ptr1, ptr2, count) == 0;
	}

	public unsafe static bool MemCmp(byte* ptr1, byte* ptr2, int length1, int length2)
	{
		if (length1 != length2)
		{
			return false;
		}
		if (ptr1 == ptr2 || length1 == 0)
		{
			return true;
		}
		if (ptr1 == null || ptr2 == null)
		{
			return false;
		}
		return memcmp(ptr1, ptr2, length1) == 0;
	}

	public static string CompressedBase64(byte[] data)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (GZipStream gZipStream = new GZipStream(memoryStream, CompressionMode.Compress))
		{
			gZipStream.Write(data, 0, data.Length);
		}
		return Convert.ToBase64String(memoryStream.ToArray());
	}

	public static byte[] DecompressedBase64(string compressedBase64)
	{
		using MemoryStream stream = new MemoryStream(Convert.FromBase64String(compressedBase64));
		using GZipStream gZipStream = new GZipStream(stream, CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		gZipStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public static bool BoundByDuty()
	{
		if ((Dalamud.Conditions[(ConditionFlag)34] || Dalamud.Conditions[(ConditionFlag)56] || Dalamud.Conditions[(ConditionFlag)95] || Dalamud.Conditions[(ConditionFlag)58] || Dalamud.Conditions[(ConditionFlag)78] || Dalamud.Conditions[(ConditionFlag)79]) && !InIslandSanctuary())
		{
			return !Diadem.IsInside;
		}
		return false;
	}

	public static bool BetweenAreas()
	{
		if (!Dalamud.Conditions[(ConditionFlag)45])
		{
			return Dalamud.Conditions[(ConditionFlag)51];
		}
		return true;
	}

	public static bool OnHomeWorld()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_009c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a1: Unknown result type (might be due to invalid IL or missing references)
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		RowRef<World>? val = ((localPlayer != null) ? new RowRef<World>?(localPlayer.CurrentWorld) : ((RowRef<World>?)null));
		IPlayerCharacter localPlayer2 = Dalamud.Objects.LocalPlayer;
		RowRef<World>? val2 = ((localPlayer2 != null) ? new RowRef<World>?(localPlayer2.HomeWorld) : ((RowRef<World>?)null));
		uint? obj;
		World value;
		if (!val.HasValue)
		{
			obj = null;
		}
		else
		{
			value = val.GetValueOrDefault().Value;
			obj = ((World)(ref value)).RowId;
		}
		uint? num = obj;
		uint? obj2;
		if (!val2.HasValue)
		{
			obj2 = null;
		}
		else
		{
			value = val2.GetValueOrDefault().Value;
			obj2 = ((World)(ref value)).RowId;
		}
		return num == obj2;
	}

	public static bool InIslandSanctuary()
	{
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		TerritoryType? rowOrDefault = Dalamud.GameData.GetExcelSheet<TerritoryType>((ClientLanguage?)null, (string)null).GetRowOrDefault((uint)Dalamud.ClientState.TerritoryType);
		if (!rowOrDefault.HasValue)
		{
			return false;
		}
		TerritoryType valueOrDefault = rowOrDefault.GetValueOrDefault();
		return ((TerritoryType)(ref valueOrDefault)).TerritoryIntendedUse.RowId == 49;
	}

	public static bool Move<T>(IList<T> list, int idx1, int idx2)
	{
		idx1 = Math.Clamp(idx1, 0, list.Count - 1);
		idx2 = Math.Clamp(idx2, 0, list.Count - 1);
		if (idx1 == idx2)
		{
			return false;
		}
		T value = list[idx1];
		if (idx1 < idx2)
		{
			for (int i = idx1; i < idx2; i++)
			{
				list[i] = list[i + 1];
			}
		}
		else
		{
			for (int num = idx1; num > idx2; num--)
			{
				list[num] = list[num - 1];
			}
		}
		list[idx2] = value;
		return true;
	}

	public static bool CheckModifier(ModifierHotkey key, bool noKey)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Expected I4, but got Unknown
		VirtualKey modifier = key.Modifier;
		if ((int)modifier != 0)
		{
			return (modifier - 16) switch
			{
				1 => Dalamud.Keys[(VirtualKey)17], 
				0 => Dalamud.Keys[(VirtualKey)16], 
				2 => Dalamud.Keys[(VirtualKey)18], 
				_ => false, 
			};
		}
		return noKey;
	}

	public static bool CheckKeyState(ModifiableHotkey key, bool noKey)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		if ((int)key.Hotkey == 0)
		{
			return noKey;
		}
		if (Dalamud.Keys[key.Hotkey] && CheckModifier(key.Modifier1, noKey: true))
		{
			return CheckModifier(key.Modifier2, noKey: true);
		}
		return false;
	}
}
