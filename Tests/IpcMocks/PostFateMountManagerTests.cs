using System;
using Xunit;
using iFate.Services;

namespace iFate.Tests.IpcMocks
{
    public class PostFateMountManagerTests
    {
        [Fact]
        public void EnsureMountedAfterFate_RequestsMountUntilTimeout()
        {
            var controller = new FakeTeleportControllerThatCanBeToggled();
            controller.MountAvailable = false;
            var mgr = new PostFateMountManager(controller, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(50));

            int attempts = 0;
            bool result = mgr.EnsureMountedAfterFate(() => controller.MountAvailable, () => { attempts++; /* can't set MountRequested; it's readonly */ });

            Assert.False(result);
            Assert.True(attempts > 0);
        }

        [Fact]
        public void EnsureMountedAfterFate_SucceedsWhenMounted()
        {
            var controller = new FakeTeleportControllerThatCanBeToggled();
            controller.MountAvailable = true;
            var mgr = new PostFateMountManager(controller, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(200));

            int attempts = 0;
            bool result = mgr.EnsureMountedAfterFate(() => controller.MountAvailable, () => { attempts++; /* can't set MountRequested; it's readonly */ });

            Assert.True(result);
            Assert.Equal(0, attempts);
        }
    }
}
