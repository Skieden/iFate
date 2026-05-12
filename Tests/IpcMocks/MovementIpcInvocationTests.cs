using System.Numerics;
using System.Collections.Generic;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class MovementIpcInvocationTests
    {
        [Fact]
        public void MoveTo_InvokesSubscriber_WhenAvailable()
        {
            var called = false;
            List<Vector3>? receivedWaypoints = null;
            var receivedFlying = false;

            var subscriber = new FakeActionSubscriber<List<Vector3>, bool>((wp, f) =>
            {
                called = true;
                receivedWaypoints = wp;
                receivedFlying = f;
            });

            var provider = new LocalProvider(subscriber);

            var mi = new iFate.MovementIpc(provider, null);
            var waypoints = new List<Vector3> { new Vector3(1f, 2f, 3f) };

            var result = mi.MoveTo(waypoints, true);

            Assert.True(result);
            Assert.True(called);
            Assert.Equal(waypoints, receivedWaypoints);
            Assert.True(receivedFlying);
        }

        private sealed class LocalProvider : iFate.Services.IIpcProvider
        {
            private readonly object sub;
            public LocalProvider(object sub) { this.sub = sub; }
            public object? GetSubscriber(string label, params System.Type[] genericArgs)
                => label == "vnavmesh.Path.MoveTo" ? this.sub : null;
        }
    }
}
