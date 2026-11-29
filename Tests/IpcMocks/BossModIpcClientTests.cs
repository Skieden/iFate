using iFate.Services;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class BossModIpcClientTests
    {
        [Fact]
        public void SetActivePreset_InvokesActionSubscriber()
        {
            var called = false;
            string? arg = null;
            var sub = new FakeActionSubscriber<string>(s => { called = true; arg = s; });

            var ok = IpcSubscriberHelper.TryInvokeActionObject(sub, "preset-name");

            Assert.True(ok);
            Assert.True(called);
            Assert.Equal("preset-name", arg);
        }

        [Fact]
        public void GetActivePreset_InvokesFuncSubscriber()
        {
            var sub = new FakeFuncSubscriber<string>(() => "preset-x");

            var ok = IpcSubscriberHelper.TryInvokeObject<string>(sub, out var result);

            Assert.True(ok);
            Assert.Equal("preset-x", result);
        }
    }
}
