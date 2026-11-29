using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class MovementIpcAdditionalTests
    {
        [Fact]
        public async Task PathfindCancelable_ReturnsTask_WhenSubscriberPresent()
        {
            var start = new Vector3(1f, 2f, 3f);
            var end = new Vector3(4f, 5f, 6f);
            var called = false;
            var receivedFlying = false;
            CancellationToken receivedToken = default;

            var subscriber = new PathfindCancelableSubscriber((s, e, f, ct) =>
            {
                called = true;
                receivedFlying = f;
                receivedToken = ct;
                var list = new List<Vector3> { s, e };
                return Task.FromResult(list);
            });

            var provider = new LocalProvider(subscriber, "vnavmesh.Nav.PathfindCancelable");
            var mi = new iFate.MovementIpc(provider, null);
            using var cancellationSource = new CancellationTokenSource();

            var task = mi.PathfindCancelable(start, end, true, cancellationSource.Token);
            Assert.NotNull(task);
            var result = await task!;

            Assert.True(called);
            Assert.True(receivedFlying);
            Assert.Equal(cancellationSource.Token, receivedToken);
            Assert.Equal(2, result.Count);
            Assert.Equal(start, result[0]);
            Assert.Equal(end, result[1]);
        }

        [Fact]
        public void NearestPoint_ReturnsValue_WhenSubscriberPresent()
        {
            var pos = new Vector3(1f, 2f, 3f);
            var subscriber = new NearestPointSubscriber((p, h, v) => new Vector3(9f, 9f, 9f));
            var provider = new LocalProvider(subscriber, "vnavmesh.Query.Mesh.NearestPoint");
            var mi = new iFate.MovementIpc(provider, null);

            var res = mi.NearestPoint(pos, 1f, 2f);
            Assert.Equal(new Vector3(9f, 9f, 9f), res);
        }

        [Fact]
        public void PointOnFloor_ReturnsValue_WhenSubscriberPresent()
        {
            var pos = new Vector3(1f, 2f, 3f);
            var subscriber = new PointOnFloorSubscriber((p, allow, vs) => new Vector3(7f, 8f, 9f));
            var provider = new LocalProvider(subscriber, "vnavmesh.Query.Mesh.PointOnFloor");
            var mi = new iFate.MovementIpc(provider, null);

            var res = mi.PointOnFloor(pos, true, 5f);
            Assert.Equal(new Vector3(7f, 8f, 9f), res);
        }

        [Fact]
        public void ExecuteLifestreamCommand_Invokes_WhenSubscriberPresent()
        {
            var called = false;
            var arg = string.Empty;
            var subscriber = new FakeActionSubscriber<string>(s => { called = true; arg = s; });
            var provider = new LocalProvider(subscriber, "Lifestream.ExecuteCommand");
            var mi = new iFate.MovementIpc(provider, null);

            var ok = mi.ExecuteLifestreamCommand("do-something");

            Assert.True(ok);
            Assert.True(called);
            Assert.Equal("do-something", arg);
        }

        // Note: `IsLifestreamBusy` uses typed Dalamud IPC subscriber APIs and
        // therefore requires the Dalamud runtime assembly. We avoid invoking
        // `MovementIpc.IsLifestreamBusy()` in unit tests to keep the test suite
        // runtime-free; other Lifestream behaviors are covered above.

        private sealed class LocalProvider : iFate.Services.IIpcProvider
        {
            private readonly object sub;
            private readonly string label;
            public LocalProvider(object sub, string label) { this.sub = sub; this.label = label; }
            public object? GetSubscriber(string label, params Type[] genericArgs)
                => string.Equals(label, this.label, StringComparison.Ordinal) ? this.sub : null;
        }

        private sealed class PathfindCancelableSubscriber
        {
            public bool HasFunction { get; set; } = true;
            private readonly Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> func;
            public PathfindCancelableSubscriber(Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> func) => this.func = func;
            public Task<List<Vector3>> InvokeFunc(Vector3 a, Vector3 b, bool c, CancellationToken ct) => func(a, b, c, ct);
        }

        private sealed class NearestPointSubscriber
        {
            public bool HasFunction { get; set; } = true;
            private readonly Func<Vector3, float, float, Vector3> func;
            public NearestPointSubscriber(Func<Vector3, float, float, Vector3> func) => this.func = func;
            public Vector3 InvokeFunc(Vector3 p, float h, float v) => func(p, h, v);
        }

        private sealed class PointOnFloorSubscriber
        {
            public bool HasFunction { get; set; } = true;
            private readonly Func<Vector3, bool, float, Vector3> func;
            public PointOnFloorSubscriber(Func<Vector3, bool, float, Vector3> func) => this.func = func;
            public Vector3 InvokeFunc(Vector3 p, bool allow, float vs) => func(p, allow, vs);
        }
    }
}
