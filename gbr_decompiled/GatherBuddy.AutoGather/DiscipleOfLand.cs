using System;
using Dalamud.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using GatherBuddy.Utilities;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather;

public static class DiscipleOfLand
{
	private static readonly sbyte _minerExpArrayIndex;

	private static readonly sbyte _botanistExpArrayIndex;

	private static readonly sbyte _fisherExpArrayIndex;

	public unsafe static int MinerLevel => ((PlayerState)PlayerState.Instance()).ClassJobLevels[_minerExpArrayIndex];

	public unsafe static int BotanistLevel => ((PlayerState)PlayerState.Instance()).ClassJobLevels[_botanistExpArrayIndex];

	public unsafe static int FisherLevel => ((PlayerState)PlayerState.Instance()).ClassJobLevels[_fisherExpArrayIndex];

	public unsafe static int Gathering => ((PlayerState)PlayerState.Instance()).Attributes[72];

	public unsafe static int Perception => ((PlayerState)PlayerState.Instance()).Attributes[73];

	public unsafe static DateTime NextTreasureMapAllowance => ((UIState)UIState.Instance()).GetNextMapAllowanceDateTime();

	public unsafe static void RefreshNextTreasureMapAllowance()
	{
		if (Throttler.Throttle("RequestResetTimestamps", 1000))
		{
			((UIState)UIState.Instance()).RequestResetTimestamps();
		}
	}

	static DiscipleOfLand()
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		ClassJob row = Dalamud.GameData.GetExcelSheet<ClassJob>((ClientLanguage?)null, (string)null).GetRow(16u);
		_minerExpArrayIndex = ((ClassJob)(ref row)).ExpArrayIndex;
		row = Dalamud.GameData.GetExcelSheet<ClassJob>((ClientLanguage?)null, (string)null).GetRow(17u);
		_botanistExpArrayIndex = ((ClassJob)(ref row)).ExpArrayIndex;
		row = Dalamud.GameData.GetExcelSheet<ClassJob>((ClientLanguage?)null, (string)null).GetRow(18u);
		_fisherExpArrayIndex = ((ClassJob)(ref row)).ExpArrayIndex;
	}
}
