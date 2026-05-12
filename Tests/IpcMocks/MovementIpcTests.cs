using System.Numerics;
using Xunit;
using iFate.Services;

namespace iFate.Tests.IpcMocks
{
    public class MovementIpcTests
    {
        [Fact]
        public void ListWaypoints_ReturnsEmpty_WhenNoSubscriber()
        {
            var fake = new MovementIpcProviderFake();
            var mi = new iFate.MovementIpc(fake, null); // No-op change for refresh
            var list = mi.ListWaypoints();
            Assert.NotNull(list);
            Assert.Empty(list);
        }

        [Fact]
        public void IsVnavmeshAvailable_False_WhenNoSubscriber()
        {
            var fake = new MovementIpcProviderFake();
            var mi = new iFate.MovementIpc(fake, null);
            Assert.False(mi.IsVnavmeshAvailable());
        }
    }
}
