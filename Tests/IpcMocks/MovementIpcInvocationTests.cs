using System.Collections.Generic;
using System.Numerics;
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

        [Fact]
        public void MoveTo_FallsBackToArrayBoolSubscriber_WhenListBoolUnavailable()
        {
            var called = false;
            Vector3[]? receivedWaypoints = null;
            var receivedFlying = false;

            var subscriber = new FakeActionSubscriber<Vector3[], bool>((wp, f) =>
            {
                called = true;
                receivedWaypoints = wp;
                receivedFlying = f;
            });

            var provider = new TypedProvider(subscriber, typeof(Vector3[]), typeof(bool), typeof(Action));

            var mi = new iFate.MovementIpc(provider, null);
            var waypoints = new List<Vector3> { new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f) };

            var result = mi.MoveTo(waypoints, true);

            Assert.True(result);
            Assert.True(called);
            Assert.NotNull(receivedWaypoints);
            Assert.Equal(waypoints, receivedWaypoints!);
            Assert.True(receivedFlying);
        }

        private sealed class LocalProvider : iFate.Services.IIpcProvider
        {
            private readonly object sub;
            public LocalProvider(object sub) { this.sub = sub; }
            public object? GetSubscriber(string label, params System.Type[] genericArgs)
                => label == "vnavmesh.Path.MoveTo" ? this.sub : null;
        }

        private sealed class TypedProvider : iFate.Services.IIpcProvider
        {
            private readonly object sub;
            private readonly Type[] genericArgs;

            public TypedProvider(object sub, params Type[] genericArgs)
            {
                this.sub = sub;
                this.genericArgs = genericArgs;
            }

            public object? GetSubscriber(string label, params Type[] genericArgs)
                => label == "vnavmesh.Path.MoveTo" && genericArgs.SequenceEqual(this.genericArgs)
                    ? this.sub
                    : null;
        }
    }
}
