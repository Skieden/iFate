using System;
using System.Collections.Generic;
using System.Numerics;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class MovementIpcMoreTests
    {
        [Fact]
        public void StopPath_InvokesSubscriber_WhenAvailable()
        {
            var called = false;
            var sub = new StopSubscriber(() => called = true);
            var provider = new LocalProvider(sub, "vnavmesh.Path.Stop");
            var mi = new iFate.MovementIpc(provider, null);

            var result = mi.StopPath();
            Assert.True(result);
            Assert.True(called);
        }

        [Fact]
        public void IsPathRunning_ReturnsTrue_WhenSubscriberReportsTrue()
        {
            var sub = new FakeFuncSubscriber<bool>(() => true);
            var provider = new LocalProvider(sub, "vnavmesh.Path.IsRunning");
            var mi = new iFate.MovementIpc(provider, null);

            Assert.True(mi.IsPathRunning());
        }

        [Fact]
        public void PathfindAndMoveTo_InvokesSubscriber_ReturnsTrue()
        {
            var called = false;
            Vector3? receivedDest = null;
            var receivedFlying = false;
            var sub = new PathfindAndMoveToSubscriber((dest, fly) =>
            {
                called = true;
                receivedDest = dest;
                receivedFlying = fly;
                return true;
            });
            var provider = new LocalProvider(sub, "vnavmesh.SimpleMove.PathfindAndMoveTo");
            var mi = new iFate.MovementIpc(provider, null);
            var dest = new Vector3(10f, 11f, 12f);
            var ok = mi.PathfindAndMoveTo(dest, true);
            Assert.True(ok);
            Assert.True(called);
            Assert.Equal(dest, receivedDest);
            Assert.True(receivedFlying);
        }

        [Fact]
        public void ListWaypoints_ReturnsList_WhenSubscriberPresent()
        {
            var list = new List<Vector3> { new Vector3(1f, 2f, 3f) };
            var sub = new ListWaypointsSubscriber(list);
            var provider = new LocalProvider(sub, "vnavmesh.Path.ListWaypoints");
            var mi = new iFate.MovementIpc(provider, null);

            var res = mi.ListWaypoints();
            Assert.NotNull(res);
            Assert.Single(res);
            Assert.Equal(list[0], res[0]);
        }

        [Fact]
        public void AbortLifestream_InvokesSubscriber_WhenAvailable()
        {
            var called = false;
            var sub = new StopSubscriber(() => called = true);
            var provider = new LocalProvider(sub, "Lifestream.Abort");
            var mi = new iFate.MovementIpc(provider, null);

            var ok = mi.AbortLifestream();
            Assert.True(ok);
            Assert.True(called);
        }

        private sealed class LocalProvider : iFate.Services.IIpcProvider
        {
            private readonly object sub;
            private readonly string label;
            public LocalProvider(object sub, string label) { this.sub = sub; this.label = label; }
            public object? GetSubscriber(string label, params Type[] genericArgs) => string.Equals(label, this.label, StringComparison.Ordinal) ? this.sub : null;
        }

        private sealed class StopSubscriber
        {
            public bool HasAction { get; set; } = true;
            public bool HasFunction { get; } = false;
            private readonly Action action;
            public StopSubscriber(Action action) { this.action = action; }
            public void InvokeAction() { action(); }
        }

        private sealed class PathfindAndMoveToSubscriber
        {
            public bool HasAction { get; set; } = false;
            public bool HasFunction { get; set; } = true;
            private readonly Func<Vector3, bool, bool> func;
            public PathfindAndMoveToSubscriber(Func<Vector3, bool, bool> func) => this.func = func;
            public bool InvokeFunc(Vector3 dest, bool flying) => this.func(dest, flying);
        }

        private sealed class ListWaypointsSubscriber
        {
            public bool HasFunction { get; set; } = true;
            private readonly List<Vector3> list;
            public ListWaypointsSubscriber(List<Vector3> list) { this.list = list; }
            public List<Vector3> InvokeFunc() => this.list;
        }
    }
}
