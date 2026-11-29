using iFate.Services;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class TeleportOrchestratorTests
    {
        [Fact]
        public void TryStartTeleport_Stages_WhenNotMounted()
        {
            var fake = new FakeTeleportController { ShouldTeleportSucceed = true };
            // Make EnsureMounted return false to simulate not mounted
            var controller = new FakeTeleportControllerThatCanBeToggled();
            controller.MountAvailable = false;
            var orchestrator = new TeleportOrchestrator(controller);
            var (started, staged) = orchestrator.TryStartTeleport(123);
            Assert.False(started);
            Assert.True(staged);
        }

        [Fact]
        public void TryStartTeleport_Starts_WhenMounted()
        {
            var controller = new FakeTeleportControllerThatCanBeToggled();
            controller.MountAvailable = true;
            controller.ShouldTeleportSucceed = true;
            var orchestrator = new TeleportOrchestrator(controller);
            var (started, staged) = orchestrator.TryStartTeleport(123);
            Assert.True(started);
            Assert.False(staged);
        }
    }
}
