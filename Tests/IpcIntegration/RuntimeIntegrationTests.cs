using System.Threading.Tasks;
using Xunit;

namespace iFate.Tests.Integration
{
    public class RuntimeIntegrationTests
    {
        [Fact(Skip = "Requires runtime runner with Dalamud/FFXIV assemblies")]
        public async Task Telepo_BindAndTeleport_Smoke()
        {
            // This test is a smoke test intended to run on a host that provides Dalamud and FFXIVClientStructs.
            // It expects that TelepoAdapter.BindToRuntime() finds the Telepo type and that TelepoAdapter.Teleport returns a bool.

            iFate.Services.TelepoAdapter.BindToRuntime();

            // Attempt a harmless teleport (best-effort) — the number is illustrative.
            var result = iFate.Services.TelepoAdapter.Teleport(1);

            Assert.IsType<bool>(result);
            await Task.CompletedTask;
        }
    }
}
