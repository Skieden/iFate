using System.Numerics;
using iFate.Services;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class TeleportEndToEndTests
    {
        [Fact]
        public void FullManualTeleportFlow_Stages_Starts_And_Clears()
        {
            var controller = new FakeTeleportControllerThatCanBeToggled();
            controller.MountAvailable = false; // initially not mounted
            controller.ShouldTeleportSucceed = true;
            var orchestrator = new TeleportOrchestrator(controller);
            var manager = new TeleportManager(orchestrator);

            var hint = new AetheryteRouteHint(123, 1, "Test", new Vector2(50, 50), 0f, 100u, false, "");
            manager.StageTeleport(hint, new Vector3(0, 0, 0));

            // Still staged because not mounted
            manager.Process(new Vector3(0, 0, 0), () => false, () => false, () => true, () => { }, 30, 5f);
            Assert.NotNull(manager.ActiveManualTeleport);
            Assert.Equal(DateTime.MinValue, manager.ActiveManualTeleport!.StartedUtc);

            // Mount becomes available and player mounts
            controller.MountAvailable = true;
            manager.Process(new Vector3(0, 0, 0), () => true, () => false, () => true, () => { }, 30, 5f);
            Assert.NotNull(manager.ActiveManualTeleport);
            Assert.NotEqual(DateTime.MinValue, manager.ActiveManualTeleport!.StartedUtc);

            // Simulate player arrival near planned aetheryte -> should clear
            var arrivedPos = new Vector3(50, 0, 50);
            manager.Process(arrivedPos, () => true, () => false, () => true, () => { }, 30, 5f);
            Assert.Null(manager.ActiveManualTeleport);
        }
    }
}
