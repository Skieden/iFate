using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.AutoGather;

public class AutoGatherConfig
{
	public enum SortingType
	{
		None,
		Location
	}

	public float MountUpDistance { get; set; } = 15f;

	public float LandingDistance { get; set; } = 6f;

	public uint AutoGatherMountId { get; set; } = 1u;

	public bool MoveWhileMounting { get; set; }

	public Dictionary<uint, List<Vector3>> BlacklistedNodesByTerritoryId { get; set; } = new Dictionary<uint, List<Vector3>>();

	public bool UseGivingLandOnCooldown { get; set; }

	public int TimedNodePrecog { get; set; } = 20;

	public bool DoGathering { get; set; } = true;

	public bool AutoRetainerMultiMode { get; set; }

	public int AutoRetainerMultiModeThreshold { get; set; } = 300;

	public bool AutoRetainerDelayForTimedNodes { get; set; } = true;

	public float NavResetCooldown { get; set; } = 3f;

	public float NavResetThreshold { get; set; } = 2f;

	public bool ForceWalking { get; set; }

	public float FarNodeFilterDistance { get; set; } = 50f;

	public bool DisableFlagPathing { get; set; }

	public bool DoMaterialize { get; set; }

	public bool DoReduce { get; set; }

	public bool AlwaysReduceAllItems { get; set; }

	public bool DoRepair { get; set; }

	public int RepairThreshold { get; set; } = 50;

	public bool HonkMode { get; set; } = true;

	public SortingType SortingMethod { get; set; } = SortingType.Location;

	public bool TeleportToNextNode { get; set; }

	public bool GoHomeWhenIdle { get; set; } = true;

	public bool GoHomeWhenDone { get; set; } = true;

	public bool UseSkillsForFallbackItems { get; set; }

	public bool AbandonNodes { get; set; }

	public uint ExecutionDelay { get; set; }

	public bool CheckRetainers { get; set; }

	public string LifestreamCommand { get; set; } = "auto";

	public int SoundPlaybackVolume { get; set; } = 100;

	public bool FishDataCollection { get; set; }

	public bool AlwaysGatherMaps { get; set; }

	public int MaxFishingSpotMinutes { get; set; }

	public bool UseNavigation { get; set; } = true;

	public bool UseAutoHook { get; set; } = true;

	public bool DisableAutoHookOnStop { get; set; }

	public bool UseExistingAutoHookPresets { get; set; }

	public bool EnableSurfaceSlap { get; set; }

	public int SurfaceSlapGPThreshold { get; set; } = 200;

	public bool SurfaceSlapGPAbove { get; set; } = true;

	public bool EnableIdenticalCast { get; set; }

	public int IdenticalCastGPThreshold { get; set; } = 350;

	public bool IdenticalCastGPAbove { get; set; } = true;

	public bool EnableAmbitiousLure { get; set; }

	public int AmbitiousLureGPThreshold { get; set; } = 200;

	public bool AmbitiousLureGPAbove { get; set; } = true;

	public bool EnableModestLure { get; set; }

	public int ModestLureGPThreshold { get; set; } = 200;

	public bool ModestLureGPAbove { get; set; }

	public bool UseHookTimers { get; set; }

	public bool AutoCollectablesFishing { get; set; } = true;

	public bool DiademAutoAetherCannon { get; set; }

	public bool DiademWindmireJumps { get; set; }

	public bool DiademFarmCloudedNodes { get; set; } = true;

	public bool DeferRepairDuringFishingBuffs { get; set; } = true;

	public bool DeferReductionDuringFishingBuffs { get; set; } = true;

	public bool DeferMateriaExtractionDuringFishingBuffs { get; set; } = true;

	public bool UseFood { get; set; }

	public uint FoodItemId { get; set; }

	public bool UseMedicine { get; set; }

	public uint MedicineItemId { get; set; }

	public bool UseCordialForFishing { get; set; }

	public int CordialForFishingGPThreshold { get; set; }

	public bool UsePatience { get; set; } = true;

	public bool UsePrizeCatch { get; set; }

	public int PrizeCatchGPThreshold { get; set; } = 200;

	public bool PrizeCatchGPAbove { get; set; } = true;

	public bool UseChum { get; set; }

	public int ChumGPThreshold { get; set; } = 100;

	public bool ChumGPAbove { get; set; } = true;

	public bool DisableRandomLandingPositions { get; set; }
}
