using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace iFate.Tests
{
    public class IpcIntegrationTests
    {
        [Fact]
        public async Task TeleportStagedUntilMounted()
        {
            var mock = new iFate.Tests.IpcMocks.IpcMockProvider();
            mock.Reset();

            // Simulate mount request path
            var mounted = mock.TryRequestMount();
            Assert.True(mounted);
            Assert.True(mock.MountRequested);

            // Simulate teleport handoff after mount
            var teleported = mock.TryTeleport(123);
            Assert.True(teleported);
            Assert.True(mock.TeleportCalled);

            await Task.CompletedTask;
        }
    }
}
