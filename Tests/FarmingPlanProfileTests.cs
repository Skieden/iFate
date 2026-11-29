using iFate.Services;
using Newtonsoft.Json;
using Xunit;

namespace iFate.Tests;
public sealed class FarmingPlanProfileTests
{
    [Fact]
    public void PlanRoundTripRetainsCurrentRecoveryCommandsHistoryAndMaintenanceOptIns()
    {
        var source = new FarmingRunSettings { FateLimit = 42, Zones = [816], PostRunCommands = "/logout",
            FeedThavnairianOnion = true, ExtractEquippedMateria = true, StaffCloseGame = true,
            OccultJobRecovery = new() { Character = 7 }, TradeOrders = [new() { ItemId = 123, TargetQuantity = 9 }] };
        var profile = FarmingPlanProfiles.Capture("  Current zone  ", source);
        Assert.DoesNotContain("PostRunCommands", profile.PlanJson);
        Assert.DoesNotContain("OccultJobRecovery", profile.PlanJson);
        Assert.DoesNotContain("FeedThavnairianOnion", profile.PlanJson);
        var current = new FarmingRunSettings { PostRunCommands = "/echo finished", History = [new(DateTime.UtcNow, DateTime.UtcNow, 0, 1, "test")] };
        var restored = FarmingPlanProfiles.Read(profile, current);
        Assert.Equal(42, restored.FateLimit); Assert.Equal(new uint[] { 816 }, restored.Zones);
        Assert.Equal(9, Assert.Single(restored.TradeOrders).TargetQuantity);
        Assert.Equal("/echo finished", restored.PostRunCommands); Assert.Same(current.History, restored.History);
        Assert.False(restored.FeedThavnairianOnion); Assert.False(restored.ExtractEquippedMateria); Assert.False(restored.StaffCloseGame);
        Assert.Equal("Current zone", profile.Name);
    }

    [Fact]
    public void MalformedAndOversizedProfilesCannotBeApplied()
    {
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => FarmingPlanProfiles.Read(new() { PlanJson = "[" }, new()));
        Assert.Throws<ArgumentException>(() => FarmingPlanProfiles.Read(new() { PlanJson = new string('x', 128001) }, new()));
        Assert.Throws<ArgumentException>(() => FarmingPlanProfiles.Capture(" ", new()));
    }

    [Fact]
    public void RecoveryIntentSurvivesReloadAndNewOptionalFeaturesDefaultOff()
    {
        var configuration = new Configuration { PendingInventoryMaintenance = new() { Character = 7, Submitted = true,
            Kind = InventoryMaintenanceKind.Onion, Bags = new() { ["8166:0"] = 1 } } };
        var saved = JsonConvert.DeserializeObject<Configuration>(JsonConvert.SerializeObject(configuration))!;
        Assert.True(saved.PendingInventoryMaintenance!.Submitted); Assert.Equal(7ul, saved.PendingInventoryMaintenance.Character);
        Assert.Equal(1, saved.PendingInventoryMaintenance.Bags["8166:0"]);
        Assert.False(saved.FarmingRun.FeedThavnairianOnion); Assert.False(saved.FarmingRun.ExtractEquippedMateria);
        Assert.False(saved.FarmingRun.PauseOnDutyReady); Assert.False(saved.AutoApplyCharacterFarmingProfile);
    }
}
