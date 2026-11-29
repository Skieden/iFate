namespace iFate.Services;

public enum FarmingSpendMode { ShoppingList, SpendAll, SpendBudget, BuyQuantity }
public enum FarmingRepairMode { SelfThenNpc, SelfOnly, NpcOnly }
public enum FarmingSort { BonusWithTwist, Progress, Bonus, Urgency, Distance, TimeRemaining, Level, Name }
public sealed class FarmingSortEntry { public FarmingSort Criterion { get; set; } public bool Descending { get; set; } }
public sealed class FarmingIdleSpot { public string Name { get; set; } = "Idle spot"; public uint Zone { get; set; } public float X { get; set; } public float Y { get; set; } public float Z { get; set; } }

public sealed partial class FarmingRunSettings
{
    public string AutomaticGoal { get; set; } = "";
    public int RelicWeaponCount { get; set; } = 1;
    public int YokaiMedalTarget { get; set; } = 10;
    public List<uint> SkipYokaiMinions { get; set; } = [];
    public bool SkipOwnedYokaiWeapons { get; set; } = true;
    public bool EquipYokaiWatch { get; set; } = true;
    public FarmingSpendMode SpendMode { get; set; }
    public int SpendBudget { get; set; } = 1000;
    public int BuyQuantity { get; set; } = 10;
    public int KeepGemstoneReserve { get; set; }
    public bool StopAfterTrading { get; set; }
    public bool AutomaticVendor { get; set; }
    public FarmingRepairMode RepairMode { get; set; }
    public bool AutomaticGcMender { get; set; }
    public bool KeepLastGearsetGrinding { get; set; }
    public bool ApplyGearsetOnStart { get; set; } = true;
    public int MaximumFateDurationSeconds { get; set; }
    public bool RelativeLevelFilter { get; set; }
    public int LevelsBelow { get; set; } = 5;
    public int LevelsAbove { get; set; } = 5;
    public bool SwapZonesWhenEmpty { get; set; } = true;
    public bool MountWhileWaiting { get; set; }
    public bool FlyHigher { get; set; }
    public int FlyHeightMinimum { get; set; } = 10;
    public int FlyHeightMaximum { get; set; } = 30;
    public int ChocoboStance { get; set; }
    public List<int> ExcludedRules { get; set; } = [];
    public List<int> ExcludedTypes { get; set; } = [];
    public bool BlacklistAfterDeaths { get; set; }
    public int DeathsBeforeBlacklist { get; set; } = 3;
    public List<FarmingSortEntry> SortOrder { get; set; } = [];
    public bool DeferFreshBonus { get; set; }
    public int DeferBonusMinutes { get; set; } = 3;
    public bool ReviveAndReturn { get; set; } = true;
    public bool RecoveryEnabled { get; set; } = true;
    public int RescueAfterMinutes { get; set; } = 5;
    public bool ResumeAfterRecoverableFault { get; set; }
    public bool CollectItemsAndHandIn { get; set; } = true;
    public int CollectionBatchSize { get; set; } = 5;
    public bool PullManyMobs { get; set; }
    public int PullReach { get; set; } = 25;
    public int PullMaximum { get; set; } = 10;
    public int PullStopHp { get; set; } = 50;
    public int PullResumeHp { get; set; } = 70;
    public bool SummonChocobo { get; set; }
    public bool RestockGreens { get; set; }
    public int GreensRestockBelow { get; set; } = 5;
    public int GreensStockTarget { get; set; } = 99;
    public int GreensGilReserve { get; set; } = 10000;
    public bool RotateInstances { get; set; }
    public bool RotateWorlds { get; set; }
    public List<uint> RotationWorlds { get; set; } = [];
    public int TravelCooldownSeconds { get; set; } = 180;
    public List<uint> ExtraConsumables { get; set; } = [];
    public string Language { get; set; } = "";
    public bool LcarsInterface { get; set; } = true;
    public string Theme { get; set; } = "Default";
    public bool LightTheme { get; set; }
    public bool ShowOnLogin { get; set; }
    public bool DragWindowAnywhere { get; set; }
    public string FateNameFormat { get; set; } = "L{Level} {Name}";
    public string PostRunCommands { get; set; } = "";
    public bool ReactionPacing { get; set; }
    public int ReactionMinimumSeconds { get; set; } = 1;
    public int ReactionMaximumSeconds { get; set; } = 6;
    public bool VaryFateSelection { get; set; }
    public bool TuneBossModMovement { get; set; }
    public int DodgeDelayMinimum { get; set; }
    public int DodgeDelayMaximum { get; set; } = 1;
    public int MoveDelayMinimum { get; set; }
    public int MoveDelayMaximum { get; set; }
    public int HazardMarginMinimum { get; set; }
    public int HazardMarginMaximum { get; set; } = 2;
    public bool ScheduledBreaks { get; set; }
    public int FatesBeforeBreak { get; set; } = 20;
    public int BreakMinimumMinutes { get; set; } = 5;
    public int BreakMaximumMinutes { get; set; } = 10;
    public bool WanderOnBreak { get; set; }
    public List<FarmingIdleSpot> IdleSpots { get; set; } = [];
    public List<uint> BreakCities { get; set; } = [129, 132, 1185, 1186];
    public int WanderMinimumMeters { get; set; } = 25;
    public int WanderMaximumMeters { get; set; } = 80;
    public int BreakPauseMinimumSeconds { get; set; } = 3;
    public int BreakPauseMaximumSeconds { get; set; } = 8;
    public bool DeclinePartyInvites { get; set; }
    public int InviteDelayMinimumSeconds { get; set; } = 2;
    public int InviteDelayMaximumSeconds { get; set; } = 6;
    public bool ReplyToInvites { get; set; }
    public string InviteReplyChannel { get; set; } = "tell";
    public string InviteReplyMessage { get; set; } = "";
    public bool StaffPause { get; set; }
    public bool StaffToast { get; set; }
    public bool StaffChatAlert { get; set; }
    public bool StaffSound { get; set; }
    public int StaffBeepCount { get; set; } = 3;
    public int StaffBeepMilliseconds { get; set; } = 250;
    public int StaffBeepFrequency { get; set; } = 900;
    public bool StaffCloseGame { get; set; }
    public List<string> StaffCommands { get; set; } = [];
}
