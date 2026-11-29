using iFate.Services;
using Newtonsoft.Json;
using Xunit;

namespace iFate.Tests;

public sealed class FarmingSettingsPersistenceTests
{
    [Fact]
    public void ParitySettingsAndScopedBlacklistsSurviveReloadWithoutEnablingUncappedLimits()
    {
        var defaults = new FarmingRunSettings();
        Assert.True(defaults.AutoRecoverCombat);
        Assert.True(defaults.OptimizeFateClearSpeed);
        Assert.False(defaults.AutoResumeAfterDuty); Assert.False(defaults.GenerateBossModObstacleMaps);
        Assert.False(defaults.LimitGatherCount); Assert.False(defaults.LimitGatherDistance); Assert.False(defaults.LimitViperDashDistance);
        var saved = new FarmingRunSettings { AutoRecoverCombat = false, OptimizeFateClearSpeed = false, BreakActivity = FarmingBreakActivity.SavedSpot,
            AutoResumeAfterDuty = true, GenerateBossModObstacleMaps = true,
            LimitGatherDistance = true, PullReach = 42, LimitGatherCount = true, PullMaximum = 7,
            LimitViperDashDistance = true, ViperDashMinimumDistance = 8,
            TypeBlacklistGroups = [new() { Scope = FateBlacklistScope.Territory, Id = 813, Types = [2] }] };
        var loaded = JsonConvert.DeserializeObject<FarmingRunSettings>(JsonConvert.SerializeObject(saved), new FarmingRunSettingsConverter())!;
        Assert.True(loaded.AutoResumeAfterDuty); Assert.True(loaded.GenerateBossModObstacleMaps);
        Assert.False(loaded.AutoRecoverCombat);
        Assert.False(loaded.OptimizeFateClearSpeed); Assert.Equal(FarmingBreakActivity.SavedSpot, loaded.BreakActivity);
        Assert.True(loaded.LimitGatherCount); Assert.Equal(7, loaded.PullMaximum); Assert.Equal(42, loaded.PullReach);
        Assert.True(loaded.LimitViperDashDistance); Assert.Equal(8, loaded.ViperDashMinimumDistance);
        Assert.True(FarmingParityPolicy.Excluded(loaded.TypeBlacklistGroups, 813, 3, 2));
        var malformed = JsonConvert.DeserializeObject<FarmingRunSettings>("""{"TypeBlacklistGroups":[null,{"Types":null}]}""", new FarmingRunSettingsConverter())!;
        Assert.Empty(Assert.Single(malformed.TypeBlacklistGroups).Types);
    }
    [Fact]
    public void RepeatedReloadsDoNotAppendDefaultCitiesOrChangeGoals()
    {
        var settings = new FarmingRunSettings { BreakCities = [129, 132, 129], FateLimit = 42, Zones = [1188, 1189], FoodItemId = 123, TradeOrders = [new() { ItemId = 456, TargetQuantity = 7 }] };
        for (var i = 0; i < 5; i++) settings = JsonConvert.DeserializeObject<FarmingRunSettings>(JsonConvert.SerializeObject(settings), new FarmingRunSettingsConverter())!;
        Assert.Equal(new uint[] { 129, 132 }, settings.BreakCities);
        Assert.Equal(new uint[] { 1188, 1189 }, settings.Zones);
        Assert.Equal(42, settings.FateLimit);
        Assert.Equal(123u, settings.FoodItemId);
        Assert.Single(settings.TradeOrders);
        Assert.Equal(7, settings.TradeOrders[0].TargetQuantity);
    }

    [Fact]
    public void NewTravelSupplyAndReactionOptionsRoundTripWithoutEnablingDefaults()
    {
        var defaults = JsonConvert.DeserializeObject<FarmingRunSettings>("{}", new FarmingRunSettingsConverter())!;
        Assert.False(defaults.RestockGreens); Assert.False(defaults.RotateInstances); Assert.False(defaults.RotateWorlds); Assert.False(defaults.ReactionRulesEnabled);
        var saved = new FarmingRunSettings { RestockGreens = true, GreensGilReserve = 25000, RotateInstances = true,
            RotateWorlds = true, RotationWorlds = [80, 81], ReactionRulesEnabled = true,
            ReactionRules = [new() { Id = "stable", Enabled = true, JobId = 24, Special = "HealSingle" }] };
        var loaded = JsonConvert.DeserializeObject<FarmingRunSettings>(JsonConvert.SerializeObject(saved), new FarmingRunSettingsConverter())!;
        Assert.True(loaded.RestockGreens); Assert.Equal(25000, loaded.GreensGilReserve);
        Assert.True(loaded.RotateInstances); Assert.True(loaded.RotateWorlds); Assert.Equal(new uint[] { 80, 81 }, loaded.RotationWorlds);
        Assert.True(loaded.ReactionRulesEnabled); Assert.Equal("stable", Assert.Single(loaded.ReactionRules).Id);
    }

    [Fact]
    public void TimelineBindingsAndJobRecoverySurviveReload()
    {
        var saved = new FarmingRunSettings { TimelinesEnabled = true, SelectedTimelineId = "profile", OccultBuffUpkeep = true,
            OccultCollectCoffers = true, OccultJobRecovery = new() { Character = 123, Territory = 1346, Original = 3, Requested = 0 },
            Timelines = [new() { Id = "profile", Territory = 1234, Source = "10 \"Mechanic\"", Reactions = [new() { Name = "Mechanic", JobId = 24, Action = FarmingReactionAction.RotationSolverSpecial, Special = "DefenseArea" }] }] };
        var loaded = JsonConvert.DeserializeObject<FarmingRunSettings>(JsonConvert.SerializeObject(saved), new FarmingRunSettingsConverter())!;
        Assert.True(loaded.TimelinesEnabled); Assert.True(loaded.OccultBuffUpkeep); Assert.True(loaded.OccultCollectCoffers);
        Assert.Equal("profile", loaded.SelectedTimelineId); Assert.Equal("DefenseArea", Assert.Single(Assert.Single(loaded.Timelines).Reactions).Special);
        Assert.Equal((byte)3, loaded.OccultJobRecovery!.Original); Assert.Equal(123ul, loaded.OccultJobRecovery.Character);
        var defaults = new FarmingRunSettings();
        Assert.False(defaults.TimelinesEnabled); Assert.False(defaults.OccultBuffUpkeep); Assert.False(defaults.OccultCollectCoffers);
    }

    [Fact]
    public void NullCollectionsStringsAndEntriesCannotBreakTheRunUi()
    {
        const string json = """
        {"BreakCities":null,"Zones":null,"TradeOrders":[null],"PostRunCommands":null,
         "Timelines":[null,{"Source":null,"Name":null,"Reactions":null}],"ReactionRules":[null]}
        """;
        var loaded = JsonConvert.DeserializeObject<FarmingRunSettings>(json, new FarmingRunSettingsConverter())!;
        Assert.NotEmpty(loaded.BreakCities); Assert.Empty(loaded.Zones); Assert.Empty(loaded.TradeOrders);
        Assert.Equal("", loaded.PostRunCommands); Assert.Empty(loaded.ReactionRules);
        var profile = Assert.Single(loaded.Timelines); Assert.Equal("", profile.Source); Assert.Empty(profile.Reactions);
    }

    [Fact]
    public void ExplicitlyEmptyCitiesRemainEmptyAndMissingCitiesKeepDefaults()
    {
        var empty = JsonConvert.DeserializeObject<FarmingRunSettings>("{\"BreakCities\":[]}", new FarmingRunSettingsConverter())!;
        var missing = JsonConvert.DeserializeObject<FarmingRunSettings>("{}", new FarmingRunSettingsConverter())!;
        Assert.Empty(empty.BreakCities);
        Assert.Equal(new uint[] { 129, 132, 1185, 1186 }, missing.BreakCities);
    }
}
