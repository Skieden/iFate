using System.Numerics;
using System.Collections.Generic;
using System.Threading;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class MovementIpcValidationTests
    {
        [Fact]
        public void PathfindCancelable_ReturnsNull_OnInvalidVectors()
        {
            var fake = new MovementIpcProviderFake();
            var mi = new iFate.MovementIpc(fake, null);
            var res = mi.PathfindCancelable(new Vector3(float.NaN, 0, 0), new Vector3(0, 0, 0), false, CancellationToken.None);
            Assert.Null(res);
        }

        [Fact]
        public void MoveTo_ReturnsFalse_OnInvalidWaypoints()
        {
            var fake = new MovementIpcProviderFake();
            var mi = new iFate.MovementIpc(fake, null);
            var bad = new List<Vector3> { new Vector3(float.NaN, 0, 0) };
            Assert.False(mi.MoveTo(bad, false));
            Assert.False(mi.MoveTo(null, false));
        }
    }
}
