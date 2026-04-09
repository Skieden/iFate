using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.STD;
using FFXIVClientStructs.STD.Helper;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather.Collectables;

public static class TeleportHelper
{
	public unsafe static bool TryFindAetheryteByName(string name, out TeleportInfo info, out string aetherName)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_009c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		info = default(TeleportInfo);
		aetherName = string.Empty;
		try
		{
			Telepo* ptr = Telepo.Instance();
			if (((Telepo)ptr).UpdateAetheryteList() == null)
			{
				return false;
			}
			StdVector<TeleportInfo> teleportList = ((Telepo)ptr).TeleportList;
			UnmanagedArrayEnumerator<TeleportInfo> enumerator = teleportList.GetEnumerator();
			try
			{
				while (enumerator.MoveNext())
				{
					TeleportInfo tpInfo = enumerator.Current;
					Aetheryte val = ((IEnumerable<Aetheryte>)Dalamud.GameData.GetExcelSheet<Aetheryte>((ClientLanguage?)null, (string)null)).FirstOrDefault((Func<Aetheryte, bool>)((Aetheryte x) => ((Aetheryte)(ref x)).RowId == tpInfo.AetheryteId));
					PlaceName? valueNullable = ((Aetheryte)(ref val)).PlaceName.ValueNullable;
					object obj;
					if (!valueNullable.HasValue)
					{
						obj = null;
					}
					else
					{
						PlaceName valueOrDefault = valueNullable.GetValueOrDefault();
						obj = ((object)((PlaceName)(ref valueOrDefault)).Name/*cast due to .constrained prefix*/).ToString();
					}
					string text = (string)obj;
					if (text.Contains(name, StringComparison.OrdinalIgnoreCase) || text.Contains(name, StringComparison.OrdinalIgnoreCase))
					{
						info = tpInfo;
						aetherName = text;
						return true;
					}
				}
			}
			finally
			{
				((IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(29, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to find teleportInfo: ");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
			return false;
		}
		GatherBuddy.Log.Error("Failed to find teleportInfo");
		return false;
	}

	public unsafe static bool Teleport(uint aetheryteId, byte subIndex)
	{
		return ((Telepo)Telepo.Instance()).Teleport(aetheryteId, subIndex);
	}
}
