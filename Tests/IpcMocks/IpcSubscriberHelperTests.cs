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

        [Fact]
        public void IsInvocable_WithHasAction_ReturnsTrue()
        {
            var sub = new FakeActionSubscriber<string>(_ => { });
            Assert.True(IpcSubscriberHelper.IsInvocable(sub));
        }

        [Fact]
        public void IsInvocable_WithHasFunction_ReturnsTrue()
        {
            var sub = new FakeFuncSubscriber<int, int>(x => x);
            Assert.True(IpcSubscriberHelper.IsInvocable(sub));
        }

        [Fact]
        public void IsInvocable_NeitherFlag_ReturnsFalse()
        {
            var sub = new FakeActionSubscriber<string>(_ => { }, hasAction: false);
            Assert.False(IpcSubscriberHelper.IsInvocable(sub));
        }

        [Fact]
        public void IsInvocable_Null_ReturnsFalse()
        {
            Assert.False(IpcSubscriberHelper.IsInvocable(null));
        }

        [Fact]
        public void TryInvokeActionObject_WithHasAction_InvokesAction()
        {
            var called = false;
            var sub = new FakeActionSubscriber<string>(s => { called = true; });

            var ok = IpcSubscriberHelper.TryInvokeActionObject(sub, "hello");

            Assert.True(ok);
            Assert.True(called);
        }
    }
}
