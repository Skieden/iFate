using System;
using iFate.Services;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class IpcSubscriberHelperTests
    {
        [Fact]
        public void TryInvoke_SingleArg_ReturnsValue()
        {
            var sub = new FakeFuncSubscriber<int, int>(x => x * 2);
            Assert.True(IpcSubscriberHelper.TryInvokeObject<int>(sub, out int result, 21));
            Assert.Equal(42, result);
        }

        [Fact]
        public void TryInvoke_NoFunction_ReturnsFalse()
        {
            var sub = new FakeFuncSubscriber<int, int>(x => x, hasFunction: false);
            Assert.False(IpcSubscriberHelper.TryInvokeObject<int>(sub, out int _, 1));
        }
    }
}
