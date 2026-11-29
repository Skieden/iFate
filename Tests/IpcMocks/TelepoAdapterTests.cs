using iFate.Services;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class TelepoAdapterTests
    {
        [Fact]
        public void TelepoAdapter_CanBeOverridden_ForTests()
        {
            bool called = false;
            TelepoAdapter.OverrideTeleport(id => { called = true; return true; });
            try
            {
                var ok = TelepoAdapter.Teleport(42);
                Assert.True(ok);
                Assert.True(called);
            }
            finally { TelepoAdapter.OverrideTeleport(null); }
        }
    }
}
