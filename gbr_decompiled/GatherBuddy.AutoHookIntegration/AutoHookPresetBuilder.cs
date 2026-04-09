using System;
using System.Collections.Generic;
using System.Linq;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoHookIntegration.Models;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.FishTimer;
using GatherBuddy.Models;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoHookIntegration;

public class AutoHookPresetBuilder
{
	private const uint VersatileLureId = 29717u;

	private const uint AmbitiousLureId = 37594u;

	private const uint ModestLureId = 37595u;

	private unsafe static int GetInventoryItemCount(uint itemRowId)
	{
		return ((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount((itemRowId < 100000) ? itemRowId : (itemRowId - 100000), itemRowId >= 100000, true, true, (short)0);
	}

	private static HashSet<Fish> CollectAllFishInMoochChains(Fish[] fishList)
	{
		//IL_012e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0155: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00df: Unknown result type (might be due to invalid IL or missing references)
		HashSet<Fish> hashSet = new HashSet<Fish>();
		foreach (Fish fish in fishList)
		{
			hashSet.Add(fish);
			if (fish.Mooches.Length != 0)
			{
				Fish[] mooches = fish.Mooches;
				foreach (Fish item in mooches)
				{
					hashSet.Add(item);
				}
			}
			if (fish.Predators.Length == 0)
			{
				continue;
			}
			(Fish, int)[] predators = fish.Predators;
			for (int j = 0; j < predators.Length; j++)
			{
				Fish item2 = predators[j].Item1;
				bool isEnabled;
				Logger log;
				if (item2.IsSpearFish)
				{
					log = GatherBuddy.Log;
					Logger logger = log;
					Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(44, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("[AutoHook] Skipping spearfish predator ");
						builder.AppendFormatted(item2.Name[GatherBuddy.Language]);
						builder.AppendLiteral(" for ");
						builder.AppendFormatted(fish.Name[GatherBuddy.Language]);
					}
					logger.Warning(builder);
					continue;
				}
				log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(37, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[AutoHook] Adding predator fish ");
					builder2.AppendFormatted(item2.Name[GatherBuddy.Language]);
					builder2.AppendLiteral(" for ");
					builder2.AppendFormatted(fish.Name[GatherBuddy.Language]);
				}
				logger2.Debug(builder2);
				hashSet.Add(item2);
				if (item2.Mooches.Length != 0)
				{
					Fish[] mooches = item2.Mooches;
					foreach (Fish item3 in mooches)
					{
						hashSet.Add(item3);
					}
				}
			}
		}
		return hashSet;
	}

	private static HashSet<Fish> CollectFishInMoochChainsOnly(Fish[] fishList)
	{
		HashSet<Fish> hashSet = new HashSet<Fish>();
		foreach (Fish fish in fishList)
		{
			hashSet.Add(fish);
			if (fish.Mooches.Length != 0)
			{
				Fish[] mooches = fish.Mooches;
				foreach (Fish item in mooches)
				{
					hashSet.Add(item);
				}
			}
		}
		return hashSet;
	}

	private static HashSet<Fish> CollectFishFromSameFishingSpots(Fish[] targetFish, HashSet<Fish> existingFish)
	{
		HashSet<Fish> hashSet = new HashSet<Fish>();
		List<BiteType> list = (from f in targetFish
			select (f.Mooches.Length == 0) ? f.BiteType : f.Mooches[0].BiteType into bt
			where bt != BiteType.Unknown && bt != BiteType.None
			select bt).Distinct().ToList();
		if (list.Count == 0)
		{
			GatherBuddy.Log.Debug("[AutoHook] No valid target bite types found, skipping Surface Slap fish collection");
			return hashSet;
		}
		List<FishingSpot> list2 = targetFish.SelectMany((Fish f) => f.FishingSpots).Distinct().ToList();
		Logger log = GatherBuddy.Log;
		Logger logger = log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(85, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[AutoHook] Collecting fish from ");
			builder.AppendFormatted(list2.Count);
			builder.AppendLiteral(" fishing spots for Surface Slap (target bite types: ");
			builder.AppendFormatted(string.Join(", ", list));
			builder.AppendLiteral(")");
		}
		logger.Debug(builder);
		foreach (FishingSpot spot in list2)
		{
			List<Fish> list3 = GatherBuddy.GameData.Fishes.Values.Where((Fish f) => f.FishingSpots.Contains(spot) && !f.IsSpearFish).ToList();
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(26, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoHook] Found ");
				builder2.AppendFormatted(list3.Count);
				builder2.AppendLiteral(" fish at ");
				builder2.AppendFormatted(spot.Name);
			}
			logger2.Debug(builder2);
			foreach (Fish item in list3)
			{
				if (!existingFish.Contains(item) && list.Contains(item.BiteType))
				{
					hashSet.Add(item);
				}
			}
		}
		return hashSet;
	}

	public static List<AHCustomPresetConfig> BuildPresetsFromFish(string presetName, IEnumerable<Fish> fishList, ConfigPreset? gbrPreset = null)
	{
		Fish[] array = fishList.ToArray();
		List<AHCustomPresetConfig> list = new List<AHCustomPresetConfig>();
		if (array.Any((Fish f) => f.Predators.Length != 0 && f.Predators.All(((Fish, int) p) => !p.Item1.IsSpearFish)))
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(63, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoHook] Detected intuition fish, generating two presets for ");
				builder.AppendFormatted(presetName);
			}
			log.Information(builder);
			string text = presetName + "_Predators";
			string text2 = presetName + "_Target";
			AHCustomPresetConfig item = BuildPredatorPreset(text, text2, array, gbrPreset);
			list.Add(item);
			AHCustomPresetConfig item2 = BuildTargetPreset(text2, text, array, gbrPreset);
			list.Add(item2);
		}
		else
		{
			AHCustomPresetConfig item3 = BuildSinglePreset(presetName, array, gbrPreset);
			list.Add(item3);
		}
		return list;
	}

	public static AHCustomPresetConfig BuildPresetFromFish(string presetName, IEnumerable<Fish> fishList, ConfigPreset? gbrPreset = null)
	{
		return BuildPresetsFromFish(presetName, fishList, gbrPreset)[0];
	}

	private static AHCustomPresetConfig BuildPredatorPreset(string presetName, string targetPresetName, Fish[] targetFish, ConfigPreset? gbrPreset)
	{
		AHCustomPresetConfig aHCustomPresetConfig = new AHCustomPresetConfig(presetName);
		HashSet<Fish> hashSet = new HashSet<Fish>();
		Fish[] array = targetFish;
		foreach (Fish fish in array)
		{
			if (fish.Predators.Length == 0)
			{
				continue;
			}
			(Fish, int)[] predators = fish.Predators;
			for (int j = 0; j < predators.Length; j++)
			{
				Fish item = predators[j].Item1;
				if (item.IsSpearFish)
				{
					continue;
				}
				hashSet.Add(item);
				if (item.Mooches.Length != 0)
				{
					Fish[] mooches = item.Mooches;
					foreach (Fish item2 in mooches)
					{
						hashSet.Add(item2);
					}
				}
			}
		}
		Logger log = GatherBuddy.Log;
		Logger logger = log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(42, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[AutoHook] Predator preset '");
			builder.AppendFormatted(presetName);
			builder.AppendLiteral("': ");
			builder.AppendFormatted(hashSet.Count);
			builder.AppendLiteral(" fish total");
		}
		logger.Debug(builder);
		List<Fish> source = hashSet.Where((Fish f) => f.Mooches.Length == 0).ToList();
		List<Fish> source2 = hashSet.Where((Fish f) => f.Mooches.Length != 0).ToList();
		uint? baitId = null;
		foreach (IGrouping<uint, Fish> item4 in from f in source
			group f by f.InitialBait.Id)
		{
			uint key = item4.Key;
			if (key == 0)
			{
				continue;
			}
			uint num = key;
			if (GetInventoryItemCount(key) == 0)
			{
				log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(81, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[AutoHook] User does not have bait ");
					builder2.AppendFormatted(key);
					builder2.AppendLiteral(" in inventory, using Versatile Lure (");
					builder2.AppendFormatted(29717u);
					builder2.AppendLiteral(") instead");
				}
				logger2.Warning(builder2);
				num = 29717u;
			}
			if (!baitId.HasValue)
			{
				baitId = num;
			}
			AHHookConfig aHHookConfig = new AHHookConfig((int)num);
			foreach (Fish item5 in item4)
			{
				ConfigureHookForFish(aHHookConfig, item5);
			}
			aHCustomPresetConfig.ListOfBaits.Add(aHHookConfig);
		}
		foreach (IGrouping<uint, Fish> item6 in from f in source2
			group f by f.Mooches[^1].ItemId)
		{
			AHHookConfig aHHookConfig2 = new AHHookConfig((int)item6.Key);
			foreach (Fish item7 in item6)
			{
				ConfigureHookForFish(aHHookConfig2, item7, configureLures: false);
			}
			aHCustomPresetConfig.ListOfMooch.Add(aHHookConfig2);
		}
		HashSet<Fish> hashSet2 = new HashSet<Fish>();
		array = targetFish;
		foreach (Fish fish2 in array)
		{
			if (fish2.Predators.Length == 0)
			{
				continue;
			}
			(Fish, int)[] predators = fish2.Predators;
			for (int j = 0; j < predators.Length; j++)
			{
				Fish item3 = predators[j].Item1;
				if (!item3.IsSpearFish)
				{
					hashSet2.Add(item3);
				}
			}
		}
		foreach (Fish item8 in hashSet)
		{
			AddFishConfig(aHCustomPresetConfig, item8, hashSet2.ToArray(), hashSet);
		}
		ConfigureExtraCfg(aHCustomPresetConfig, baitId);
		aHCustomPresetConfig.ExtraCfg.SwapPresetIntuitionGain = true;
		aHCustomPresetConfig.ExtraCfg.PresetToSwapIntuitionGain = targetPresetName;
		ConfigureAutoCasts(aHCustomPresetConfig, hashSet.ToArray(), gbrPreset);
		return aHCustomPresetConfig;
	}

	private static AHCustomPresetConfig BuildTargetPreset(string presetName, string predatorPresetName, Fish[] targetFish, ConfigPreset? gbrPreset)
	{
		AHCustomPresetConfig aHCustomPresetConfig = new AHCustomPresetConfig(presetName);
		HashSet<Fish> hashSet = CollectFishInMoochChainsOnly(targetFish);
		if (GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap)
		{
			foreach (Fish item in CollectFishFromSameFishingSpots(targetFish, hashSet))
			{
				hashSet.Add(item);
			}
		}
		HashSet<Fish> source = CollectFishInMoochChainsOnly(targetFish);
		List<Fish> source2 = source.Where((Fish f) => f.Mooches.Length == 0).ToList();
		List<Fish> source3 = source.Where((Fish f) => f.Mooches.Length != 0).ToList();
		uint? baitId = null;
		foreach (IGrouping<uint, Fish> item2 in from f in source2
			group f by f.InitialBait.Id)
		{
			uint key = item2.Key;
			if (key == 0)
			{
				continue;
			}
			uint num = key;
			if (GetInventoryItemCount(key) == 0)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(81, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[AutoHook] User does not have bait ");
					builder.AppendFormatted(key);
					builder.AppendLiteral(" in inventory, using Versatile Lure (");
					builder.AppendFormatted(29717u);
					builder.AppendLiteral(") instead");
				}
				log.Warning(builder);
				num = 29717u;
			}
			if (!baitId.HasValue)
			{
				baitId = num;
			}
			AHHookConfig aHHookConfig = new AHHookConfig((int)num);
			foreach (Fish item3 in item2)
			{
				ConfigureHookForFish(aHHookConfig, item3);
			}
			aHCustomPresetConfig.ListOfBaits.Add(aHHookConfig);
		}
		foreach (IGrouping<uint, Fish> item4 in from f in source3
			group f by f.Mooches[^1].ItemId)
		{
			AHHookConfig aHHookConfig2 = new AHHookConfig((int)item4.Key);
			foreach (Fish item5 in item4)
			{
				ConfigureHookForFish(aHHookConfig2, item5, configureLures: false);
			}
			aHCustomPresetConfig.ListOfMooch.Add(aHHookConfig2);
		}
		foreach (Fish item6 in hashSet)
		{
			AddFishConfig(aHCustomPresetConfig, item6, targetFish, hashSet);
		}
		ConfigureExtraCfg(aHCustomPresetConfig, baitId);
		aHCustomPresetConfig.ExtraCfg.SwapPresetIntuitionLost = true;
		aHCustomPresetConfig.ExtraCfg.PresetToSwapIntuitionLost = predatorPresetName;
		ConfigureAutoCasts(aHCustomPresetConfig, targetFish, gbrPreset);
		return aHCustomPresetConfig;
	}

	private static AHCustomPresetConfig BuildSinglePreset(string presetName, Fish[] fishArray, ConfigPreset? gbrPreset)
	{
		AHCustomPresetConfig aHCustomPresetConfig = new AHCustomPresetConfig(presetName);
		HashSet<Fish> hashSet = CollectAllFishInMoochChains(fishArray);
		if (GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap)
		{
			foreach (Fish item in CollectFishFromSameFishingSpots(fishArray, hashSet))
			{
				hashSet.Add(item);
			}
		}
		HashSet<Fish> moochChainFish = CollectAllFishInMoochChains(fishArray);
		hashSet.Where((Fish f) => !moochChainFish.Contains(f)).ToList();
		List<Fish> source = moochChainFish.Where((Fish f) => f.Mooches.Length == 0).ToList();
		List<Fish> source2 = moochChainFish.Where((Fish f) => f.Mooches.Length != 0).ToList();
		uint? baitId = null;
		foreach (IGrouping<uint, Fish> item2 in from f in source
			group f by f.InitialBait.Id)
		{
			uint key = item2.Key;
			if (key == 0)
			{
				continue;
			}
			uint num = key;
			if (GetInventoryItemCount(key) == 0)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(81, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[AutoHook] User does not have bait ");
					builder.AppendFormatted(key);
					builder.AppendLiteral(" in inventory, using Versatile Lure (");
					builder.AppendFormatted(29717u);
					builder.AppendLiteral(") instead");
				}
				log.Warning(builder);
				num = 29717u;
			}
			if (!baitId.HasValue)
			{
				baitId = num;
			}
			AHHookConfig aHHookConfig = new AHHookConfig((int)num);
			foreach (Fish item3 in item2)
			{
				ConfigureHookForFish(aHHookConfig, item3);
			}
			aHCustomPresetConfig.ListOfBaits.Add(aHHookConfig);
		}
		foreach (IGrouping<uint, Fish> item4 in from f in source2
			group f by f.Mooches[^1].ItemId)
		{
			AHHookConfig aHHookConfig2 = new AHHookConfig((int)item4.Key);
			foreach (Fish item5 in item4)
			{
				ConfigureHookForFish(aHHookConfig2, item5, configureLures: false);
			}
			aHCustomPresetConfig.ListOfMooch.Add(aHHookConfig2);
		}
		foreach (Fish item6 in hashSet)
		{
			AddFishConfig(aHCustomPresetConfig, item6, fishArray, hashSet);
		}
		ConfigureExtraCfg(aHCustomPresetConfig, baitId);
		ConfigureAutoCasts(aHCustomPresetConfig, fishArray, gbrPreset);
		return aHCustomPresetConfig;
	}

	public static AHCustomPresetConfig BuildPresetFromRecords(string presetName, IEnumerable<FishRecord> records)
	{
		AHCustomPresetConfig aHCustomPresetConfig = new AHCustomPresetConfig(presetName);
		foreach (IGrouping<uint, FishRecord> item in from r in records
			where r.HasBait && r.HasCatch
			group r by r.BaitId)
		{
			AHHookConfig aHHookConfig = new AHHookConfig((int)item.Key);
			foreach (FishRecord item2 in item)
			{
				ConfigureHookFromRecord(aHHookConfig, item2);
			}
			aHCustomPresetConfig.ListOfBaits.Add(aHHookConfig);
		}
		return aHCustomPresetConfig;
	}

	private static void ConfigureHookForFish(AHHookConfig hookConfig, Fish fish, bool configureLures = true)
	{
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		AHBiteType aHBiteType = ConvertBiteType(fish.BiteType);
		AHHookType aHHookType = ConvertHookSet(fish.HookSet);
		if (aHBiteType == AHBiteType.Unknown || aHHookType == AHHookType.Unknown)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(48, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoHook] Unknown bite/hook type for ");
				builder.AppendFormatted(fish.Name[GatherBuddy.Language]);
				builder.AppendLiteral(", skipping");
			}
			log.Warning(builder);
			return;
		}
		BiteTimerData? biteTimers = GatherBuddy.BiteTimerService.GetBiteTimers(fish.ItemId);
		double minTime = biteTimers?.WhiskerMin ?? 0.0;
		double maxTime = biteTimers?.WhiskerMax ?? 0.0;
		Lure? requiredLure = ((fish.Lure != Lure.None) ? new Lure?(fish.Lure) : ((Lure?)null));
		if (configureLures)
		{
			ConfigureLures(hookConfig.NormalHook, fish.HookSet, requiredLure);
		}
		SetHookConfiguration(hookConfig.NormalHook, aHBiteType, aHHookType, minTime, maxTime);
		if (fish.Predators.Length != 0)
		{
			hookConfig.IntuitionHook.UseCustomStatusHook = true;
			if (configureLures)
			{
				ConfigureLures(hookConfig.IntuitionHook, fish.HookSet, requiredLure);
			}
			SetHookConfiguration(hookConfig.IntuitionHook, aHBiteType, aHHookType, minTime, maxTime);
		}
	}

	private static void ConfigureHookFromRecord(AHHookConfig hookConfig, FishRecord record)
	{
		AHBiteType aHBiteType = ConvertBiteType(record.Tug);
		AHHookType aHHookType = ConvertHookSet(record.Hook);
		if (aHBiteType != AHBiteType.Unknown && aHHookType != AHHookType.Unknown)
		{
			double num = (double)(int)record.Bite / 1000.0;
			double minTime = Math.Max(0.0, num - 1.0);
			double maxTime = num + 1.0;
			SetHookConfiguration(hookConfig.NormalHook, aHBiteType, aHHookType, minTime, maxTime);
			if (record.Flags.HasFlag(Effects.Intuition))
			{
				hookConfig.IntuitionHook.UseCustomStatusHook = true;
				SetHookConfiguration(hookConfig.IntuitionHook, aHBiteType, aHHookType, minTime, maxTime);
			}
		}
	}

	private static void SetHookConfiguration(AHBaseHookset hookset, AHBiteType biteType, AHHookType hookType, double minTime = 0.0, double maxTime = 0.0)
	{
		var (aHBaseBiteConfig, aHBaseBiteConfig2, aHBaseBiteConfig3) = biteType switch
		{
			AHBiteType.Weak => (hookset.PatienceWeak, hookset.DoubleWeak, hookset.TripleWeak), 
			AHBiteType.Strong => (hookset.PatienceStrong, hookset.DoubleStrong, hookset.TripleStrong), 
			AHBiteType.Legendary => (hookset.PatienceLegendary, hookset.DoubleLegendary, hookset.TripleLegendary), 
			_ => (null, null, null), 
		};
		if (aHBaseBiteConfig != null)
		{
			aHBaseBiteConfig.HooksetEnabled = true;
			aHBaseBiteConfig.HooksetType = hookType;
			aHBaseBiteConfig2.HooksetEnabled = true;
			aHBaseBiteConfig2.HooksetType = hookType;
			aHBaseBiteConfig3.HooksetEnabled = true;
			aHBaseBiteConfig3.HooksetType = hookType;
			if (GatherBuddy.Config.AutoGatherConfig.UseHookTimers && (minTime > 0.0 || maxTime > 0.0))
			{
				aHBaseBiteConfig.HookTimerEnabled = true;
				aHBaseBiteConfig.MinHookTimer = minTime;
				aHBaseBiteConfig.MaxHookTimer = maxTime;
				aHBaseBiteConfig2.HookTimerEnabled = true;
				aHBaseBiteConfig2.MinHookTimer = minTime;
				aHBaseBiteConfig2.MaxHookTimer = maxTime;
				aHBaseBiteConfig3.HookTimerEnabled = true;
				aHBaseBiteConfig3.MinHookTimer = minTime;
				aHBaseBiteConfig3.MaxHookTimer = maxTime;
			}
		}
	}

	private static AHBiteType ConvertBiteType(BiteType gbBiteType)
	{
		return gbBiteType switch
		{
			BiteType.Weak => AHBiteType.Weak, 
			BiteType.Strong => AHBiteType.Strong, 
			BiteType.Legendary => AHBiteType.Legendary, 
			BiteType.None => AHBiteType.None, 
			_ => AHBiteType.Unknown, 
		};
	}

	private static AHHookType ConvertHookSet(HookSet gbHookSet)
	{
		return gbHookSet switch
		{
			HookSet.Hook => AHHookType.Normal, 
			HookSet.Precise => AHHookType.Precision, 
			HookSet.Powerful => AHHookType.Powerful, 
			HookSet.DoubleHook => AHHookType.Double, 
			HookSet.TripleHook => AHHookType.Triple, 
			HookSet.Stellar => AHHookType.Stellar, 
			HookSet.None => AHHookType.None, 
			_ => AHHookType.Unknown, 
		};
	}

	private static void ConfigureLures(AHBaseHookset hookset, HookSet hookSet, Lure? requiredLure = null)
	{
		uint num = 0u;
		int gpThreshold = 0;
		bool gpThresholdAbove = true;
		bool flag = false;
		if (requiredLure == Lure.Ambitious)
		{
			num = 37594u;
			gpThreshold = GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPThreshold;
			gpThresholdAbove = GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPAbove;
			flag = true;
		}
		else if (requiredLure == Lure.Modest)
		{
			num = 37595u;
			gpThreshold = GatherBuddy.Config.AutoGatherConfig.ModestLureGPThreshold;
			gpThresholdAbove = GatherBuddy.Config.AutoGatherConfig.ModestLureGPAbove;
			flag = true;
		}
		else if (hookSet == HookSet.Powerful && GatherBuddy.Config.AutoGatherConfig.EnableAmbitiousLure)
		{
			num = 37594u;
			gpThreshold = GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPThreshold;
			gpThresholdAbove = GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPAbove;
		}
		else if (hookSet == HookSet.Precise && GatherBuddy.Config.AutoGatherConfig.EnableModestLure)
		{
			num = 37595u;
			gpThreshold = GatherBuddy.Config.AutoGatherConfig.ModestLureGPThreshold;
			gpThresholdAbove = GatherBuddy.Config.AutoGatherConfig.ModestLureGPAbove;
		}
		if (num != 0)
		{
			hookset.CastLures = new AHLuresConfig
			{
				Enabled = true,
				Id = num,
				GpThreshold = gpThreshold,
				GpThresholdAbove = gpThresholdAbove,
				LureStacks = 3,
				CancelAttempt = flag,
				LureTarget = (flag ? 1 : 0),
				OnlyWhenActiveSlap = false,
				OnlyWhenNotActiveSlap = false,
				OnlyWhenActiveIdentical = false,
				OnlyWhenNotActiveIdentical = false,
				OnlyCastLarge = false
			};
		}
	}

	private static void AddFishConfig(AHCustomPresetConfig preset, Fish fish, Fish[] targetFishList, HashSet<Fish> allFish)
	{
		if (targetFishList.Any((Fish f) => f.ItemId == fish.ItemId))
		{
			return;
		}
		Fish fish2 = targetFishList.FirstOrDefault();
		if (fish2 == null)
		{
			return;
		}
		HashSet<Fish> hashSet = new HashSet<Fish>();
		Fish fish3 = fish2;
		while (fish3.Mooches.Length != 0)
		{
			Fish fish4 = fish3.Mooches[^1];
			if (hashSet.Contains(fish4))
			{
				break;
			}
			hashSet.Add(fish4);
			fish3 = fish4;
		}
		bool flag = hashSet.Contains(fish);
		bool flag2 = false;
		if (hashSet.Count > 0)
		{
			Fish fish5 = hashSet.Last();
			flag2 = fish.BiteType == fish5.BiteType && fish.BiteType != BiteType.Unknown && fish.BiteType != BiteType.None && !flag && !targetFishList.Any((Fish f) => f.ItemId == fish.ItemId);
		}
		if (flag || flag2)
		{
			AHAutoMooch mooch = null;
			if (flag)
			{
				mooch = new AHAutoMooch(fish.ItemId);
			}
			AHAutoSurfaceSlap surfaceSlap = DetermineSurfaceSlap(fish, targetFishList, allFish);
			AHAutoIdenticalCast identicalCast = DetermineIdenticalCast(fish, targetFishList);
			AHFishConfig item = new AHFishConfig((int)fish.ItemId)
			{
				Enabled = true,
				SurfaceSlap = surfaceSlap,
				IdenticalCast = identicalCast,
				Mooch = mooch,
				NeverMooch = false
			};
			preset.ListOfFish.Add(item);
		}
	}

	private static AHAutoSurfaceSlap DetermineSurfaceSlap(Fish fish, Fish[] targetFishList, HashSet<Fish> allFish)
	{
		if (fish.SurfaceSlap != null)
		{
			return new AHAutoSurfaceSlap(enabled: true);
		}
		if (!GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap)
		{
			return new AHAutoSurfaceSlap(enabled: false);
		}
		if (targetFishList.Any((Fish f) => f.ItemId == fish.ItemId))
		{
			return new AHAutoSurfaceSlap(enabled: false);
		}
		if (allFish.Any((Fish f) => MemoryExtensions.Contains(f.Mooches, fish, null)))
		{
			return new AHAutoSurfaceSlap(enabled: false);
		}
		BiteType biteType = fish.BiteType;
		if (biteType == BiteType.Unknown || biteType == BiteType.None)
		{
			return new AHAutoSurfaceSlap(enabled: false);
		}
		Fish fish2 = targetFishList.FirstOrDefault();
		if (fish2 == null)
		{
			return new AHAutoSurfaceSlap(enabled: false);
		}
		BiteType biteType2 = ((fish2.Mooches.Length == 0) ? fish2.BiteType : fish2.Mooches[0].BiteType);
		if (biteType == biteType2 && biteType2 != BiteType.Unknown && biteType2 != BiteType.None)
		{
			int surfaceSlapGPThreshold = GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPThreshold;
			bool surfaceSlapGPAbove = GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPAbove;
			return new AHAutoSurfaceSlap(enabled: true, surfaceSlapGPThreshold, surfaceSlapGPAbove);
		}
		return new AHAutoSurfaceSlap(enabled: false);
	}

	private static AHAutoIdenticalCast DetermineIdenticalCast(Fish fish, Fish[] targetFishList)
	{
		if (!GatherBuddy.Config.AutoGatherConfig.EnableIdenticalCast)
		{
			return new AHAutoIdenticalCast(enabled: false);
		}
		if (!targetFishList.Any((Fish f) => f.ItemId == fish.ItemId))
		{
			return new AHAutoIdenticalCast(enabled: false);
		}
		int identicalCastGPThreshold = GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPThreshold;
		bool identicalCastGPAbove = GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPAbove;
		return new AHAutoIdenticalCast(enabled: true, identicalCastGPThreshold, identicalCastGPAbove);
	}

	private static void ConfigureExtraCfg(AHCustomPresetConfig preset, uint? baitId)
	{
		if (!baitId.HasValue)
		{
			GatherBuddy.Log.Warning("[AutoHook] No bait ID available for ExtraCfg, skipping Force Bait Swap configuration");
			return;
		}
		preset.ExtraCfg = new AHExtraCfg
		{
			Enabled = true,
			ForceBaitSwap = true,
			ForcedBaitId = baitId.Value
		};
	}

	private static void ConfigureAutoCasts(AHCustomPresetConfig preset, Fish[] fishList, ConfigPreset? gbrPreset)
	{
		//IL_0104: Unknown result type (might be due to invalid IL or missing references)
		//IL_013d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0142: Unknown result type (might be due to invalid IL or missing references)
		bool flag = fishList.Any((Fish f) => f.Mooches.Length != 0);
		bool flag2 = fishList.Any(delegate(Fish f)
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			Item itemData2 = f.ItemData;
			return ((Item)(ref itemData2)).IsCollectable;
		});
		bool flag3 = fishList.Any(delegate(Fish f)
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			Item itemData2 = f.ItemData;
			return ((Item)(ref itemData2)).AetherialReduce != 0;
		});
		Logger log = GatherBuddy.Log;
		Logger logger = log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(57, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[AutoHook] ConfigureAutoCasts: Fish count=");
			builder.AppendFormatted(fishList.Length);
			builder.AppendLiteral(", needsCollect=");
			builder.AppendFormatted(flag2);
		}
		logger.Debug(builder);
		foreach (Fish fish in fishList)
		{
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(41, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoHook]   Fish: ");
				builder2.AppendFormatted(fish.Name[GatherBuddy.Language]);
				builder2.AppendLiteral(" (ID:");
				builder2.AppendFormatted(fish.ItemId);
				builder2.AppendLiteral("), IsCollectable=");
				Item itemData = fish.ItemData;
				builder2.AppendFormatted(((Item)(ref itemData)).IsCollectable);
			}
			logger2.Debug(builder2);
		}
		bool num2 = (flag || flag2 || flag3) && GatherBuddy.Config.AutoGatherConfig.UsePatience;
		bool useCordialForFishing = GatherBuddy.Config.AutoGatherConfig.UseCordialForFishing;
		int cordialForFishingGPThreshold = GatherBuddy.Config.AutoGatherConfig.CordialForFishingGPThreshold;
		bool flag4 = fishList.Any((Fish f) => f.SurfaceSlap != null);
		bool flag5 = (flag4 || flag) && GatherBuddy.Config.AutoGatherConfig.UsePrizeCatch;
		bool useChum = GatherBuddy.Config.AutoGatherConfig.UseChum;
		int fisherLevel = DiscipleOfLand.FisherLevel;
		uint id = ((fisherLevel >= 60) ? 4106u : 4102u);
		int gpThreshold = ((fisherLevel >= 60) ? 560 : 200);
		AHAutoPatience castPatience = null;
		if (num2)
		{
			castPatience = new AHAutoPatience
			{
				Enabled = true,
				Id = id,
				GpThreshold = gpThreshold,
				GpThresholdAbove = true
			};
		}
		preset.AutoCastsCfg = new AHAutoCastsConfig
		{
			EnableAll = true,
			DontCancelMooch = true,
			TurnCollectOffWithoutAnimCancel = true,
			CastLine = new AHAutoCastLine
			{
				Enabled = true
			},
			CastMooch = (flag ? new AHAutoMoochCast
			{
				Enabled = true
			} : null),
			CastPatience = castPatience,
			CastCollect = (flag2 ? new AHAutoCollect
			{
				Enabled = true
			} : null),
			CastCordial = (useCordialForFishing ? new AHAutoCordial
			{
				Enabled = true,
				GpThreshold = cordialForFishingGPThreshold,
				GpThresholdAbove = false
			} : null),
			CastPrizeCatch = (flag5 ? new AHAutoPrizeCatch
			{
				Enabled = true,
				UseWhenMoochIIOnCD = false,
				UseOnlyWithIdenticalCast = false,
				UseOnlyWithActiveSlap = flag4,
				GpThreshold = GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPThreshold,
				GpThresholdAbove = GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPAbove
			} : null),
			CastChum = (useChum ? new AHAutoChum
			{
				Enabled = true,
				GpThreshold = GatherBuddy.Config.AutoGatherConfig.ChumGPThreshold,
				GpThresholdAbove = GatherBuddy.Config.AutoGatherConfig.ChumGPAbove
			} : null),
			CastThaliaksFavor = new AHAutoThaliaksFavor
			{
				Enabled = true,
				ThaliaksFavorStacks = 3,
				ThaliaksFavorRecover = 150,
				UseWhenCordialCD = useCordialForFishing
			}
		};
		log = GatherBuddy.Log;
		Logger logger3 = log;
		Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(35, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder3.AppendLiteral("[AutoHook] CastCollect configured: ");
			builder3.AppendFormatted((preset.AutoCastsCfg.CastCollect != null) ? $"Enabled={preset.AutoCastsCfg.CastCollect.Enabled}" : "null");
		}
		logger3.Debug(builder3);
	}
}
