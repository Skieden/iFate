using System;
using System.Runtime.InteropServices;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using GatherBuddy.Classes;
using GatherBuddy.Plugin;
using InteropGenerator.Runtime;
using Lumina.Excel.Sheets;

namespace GatherBuddy.SeFunctions;

public class FishLog
{
	public const uint SpearFishIdOffset = 20000u;

	private unsafe readonly byte* _fish;

	private unsafe readonly byte* _spearFish;

	private readonly uint _numFish;

	private readonly uint _numSpearFish;

	private readonly byte[] _fishStore;

	private readonly byte[] _spearFishStore;

	public event Action? Change;

	public unsafe FishLog(ISigScannerWrapper sigScanner, IDataManager gameData)
	{
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		_numFish = (uint)gameData.GetExcelSheet<FishParameter>((ClientLanguage?)null, (string)null).Count;
		_numSpearFish = (uint)gameData.GetExcelSheet<SpearfishingItem>((ClientLanguage?)null, (string)null).Count;
		BitArray val = ((PlayerState)PlayerState.Instance()).CaughtFishBitArray;
		_fish = ((BitArray)(ref val)).Pointer;
		val = ((PlayerState)PlayerState.Instance()).CaughtSpearfishBitArray;
		_spearFish = ((BitArray)(ref val)).Pointer;
		_fishStore = new byte[(_numFish + 7) / 8];
		_spearFishStore = new byte[(_numSpearFish + 7) / 8];
		CheckForChanges();
	}

	private unsafe static bool CheckForChanges(byte* ptr, byte[] data, int num)
	{
		fixed (byte* ptr2 = data)
		{
			if (Functions.MemCmpUnchecked(ptr, ptr2, num))
			{
				return false;
			}
		}
		Marshal.Copy((nint)ptr, data, 0, num);
		return true;
	}

	public unsafe bool CheckForChanges()
	{
		if (!CheckForChanges(_fish, _fishStore, _fishStore.Length) && !CheckForChanges(_spearFish, _spearFishStore, _spearFishStore.Length))
		{
			return false;
		}
		this.Change?.Invoke();
		return true;
	}

	public unsafe bool SpearFishIsUnlocked(uint spearFishId)
	{
		spearFishId -= 20000;
		if (spearFishId >= _numSpearFish)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(57, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Spearfish Id ");
				builder.AppendFormatted(spearFishId);
				builder.AppendLiteral(" is larger than number of spearfish in log ");
				builder.AppendFormatted(_numSpearFish);
				builder.AppendLiteral(".");
			}
			log.Error(builder);
			return false;
		}
		if (_spearFish == null)
		{
			GatherBuddy.Log.Error("Requesting spearfish log completion, but pointer not set.");
			return false;
		}
		uint num = spearFishId / 8;
		int num2 = (byte)spearFishId % 8;
		return ((_spearFish[num] >> num2) & 1) == 1;
	}

	public unsafe bool FishIsUnlocked(uint fishId)
	{
		if (fishId >= _numFish)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(47, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Fish Id ");
				builder.AppendFormatted(fishId);
				builder.AppendLiteral(" is larger than number of fish in log ");
				builder.AppendFormatted(_numFish);
				builder.AppendLiteral(".");
			}
			log.Error(builder);
			return false;
		}
		if (_fish == null)
		{
			GatherBuddy.Log.Error("Requesting fish log completion, but pointer not set.");
			return false;
		}
		uint num = fishId / 8;
		int num2 = (byte)fishId % 8;
		return ((_fish[num] >> num2) & 1) == 1;
	}

	public bool IsUnlocked(Fish fish)
	{
		if (fish.InLog)
		{
			if (!fish.IsSpearFish)
			{
				return FishIsUnlocked(fish.FishId);
			}
			return SpearFishIsUnlocked(fish.FishId);
		}
		return true;
	}

	public unsafe void SetAllUnlocked()
	{
		for (int i = 0; i < _fishStore.Length; i++)
		{
			_fish[i] = byte.MaxValue;
		}
	}
}
