using System.Numerics;
using iFate.Services;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class TeleportManagerTests
    {
        [Fact]
        public void StagedToStartedTransition_WhenMountBecomesAvailable()
        {
            var controller = new FakeTeleportControllerThatCanBeToggled();
            controller.MountAvailable = false; // initially not mounted
            controller.ShouldTeleportSucceed = true;
            var orchestrator = new TeleportOrchestrator(controller);
            var manager = new TeleportManager(orchestrator);

            var hint = new AetheryteRouteHint(123, 1, "Test", new Vector2(10, 10), 0f, 100u, false, "");
            manager.StageTeleport(hint, new Vector3(0, 0, 0));

            // Process while not mounted: should remain staged
            manager.Process(new Vector3(0, 0, 0), () => false, () => false, () => true, () => { }, 30, 20f);
            Assert.NotNull(manager.ActiveManualTeleport);
            Assert.Equal(DateTime.MinValue, manager.ActiveManualTeleport!.StartedUtc);

            // Now simulate mount available
            controller.MountAvailable = true;
            manager.Process(new Vector3(0, 0, 0), () => true, () => false, () => true, () => { }, 30, 20f);
            Assert.NotNull(manager.ActiveManualTeleport);
            Assert.NotEqual(DateTime.MinValue, manager.ActiveManualTeleport!.StartedUtc);
        }

        [Fact]
        public void StartedToCleared_WhenMovedFarEnough()
        {
            var controller = new FakeTeleportControllerThatCanBeToggled();
            controller.MountAvailable = true;
            controller.ShouldTeleportSucceed = true;
            var orchestrator = new TeleportOrchestrator(controller);
            var manager = new TeleportManager(orchestrator);

            var hint = new AetheryteRouteHint(123, 1, "Test", new Vector2(10, 10), 0f, 100u, false, "");
            manager.StageTeleport(hint, new Vector3(0, 0, 0));

            manager.Process(new Vector3(0, 0, 0), () => true, () => false, () => true, () => { }, 30, 1f);
            Assert.Null(manager.ActiveManualTeleport);
        }
    }
}
